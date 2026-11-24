using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Notifications.Interfaces;
using Eleven.Domain.Notifications;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Eleven.Api.IntegrationTests.Notifications;

[Collection("IntegrationTests")]
public class NotificationSenderTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory = factory;
    private readonly FakeEmailService _fakeEmail = factory.Services.GetRequiredService<FakeEmailService>();

    [Fact]
    public async Task SendAsync_DeduplicatesRecipients_IsolatesEmailFailures_AndHonorsSendEmailFlag()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var sender = scope.ServiceProvider.GetRequiredService<INotificationSender>();

        var u1 = await EnrollmentTestData.SeedStudentUserAsync(db, $"ns1_{Guid.NewGuid():N}@eleven.academy");
        var u2 = await EnrollmentTestData.SeedStudentUserAsync(db, $"ns2_{Guid.NewGuid():N}@eleven.academy");
        var content = NotificationMessageBuilder.ForAnnouncement("Notice", "Important update");
        var entityId = Guid.NewGuid();

        // 1. Empty recipients -> does nothing
        _fakeEmail.Clear();
        await sender.SendAsync([], NotificationType.AnnouncementPublished, content, entityId);
        _fakeEmail.SentEmails.Should().BeEmpty();

        // 2. Duplicate UserId deduplicated to 2 notifications and 2 emails
        await sender.SendAsync(
            [
                new NotificationRecipient(u1.Id, u1.Email),
                new NotificationRecipient(u1.Id, u1.Email),
                new NotificationRecipient(u2.Id, u2.Email)
            ],
            NotificationType.AnnouncementPublished,
            content,
            entityId);

        var saved = await db.Notifications
            .AsNoTracking()
            .Where(n => n.RelatedEntityId == entityId)
            .ToListAsync();
        saved.Should().HaveCount(2);
        saved.Select(n => n.UserId).Should().BeEquivalentTo([u1.Id, u2.Id]);
        _fakeEmail.SentEmails.Should().HaveCount(2);

        // 3. Email failure does NOT throw and still persists in-app notifications
        _fakeEmail.Clear();
        _fakeEmail.ShouldThrow = true;
        var entity2 = Guid.NewGuid();
        try
        {
            await sender.SendAsync(
                [new NotificationRecipient(u1.Id, u1.Email)],
                NotificationType.EvaluationPublished,
                content,
                entity2);

            (await db.Notifications.CountAsync(n => n.RelatedEntityId == entity2)).Should().Be(1);
            _fakeEmail.SentEmails.Should().BeEmpty();
        }
        finally
        {
            _fakeEmail.ShouldThrow = false;
        }

        // 4. sendEmail = false persists in-app without sending email
        _fakeEmail.Clear();
        var entity3 = Guid.NewGuid();
        await sender.SendAsync(
            [new NotificationRecipient(u2.Id, u2.Email)],
            NotificationType.AssignmentCreated,
            content,
            entity3,
            sendEmail: false);

        (await db.Notifications.CountAsync(n => n.RelatedEntityId == entity3)).Should().Be(1);
        _fakeEmail.SentEmails.Should().BeEmpty();
    }
}

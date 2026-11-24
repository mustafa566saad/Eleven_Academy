using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Notifications.Interfaces;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Entities;
using Eleven.Domain.Notifications;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Eleven.Api.IntegrationTests.Notifications;

[Collection("IntegrationTests")]
public class InstallmentNotificationTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory = factory;
    private readonly FakeDateTimeProvider _clock = factory.Services.GetRequiredService<FakeDateTimeProvider>();
    private readonly FakeEmailService _fakeEmail = factory.Services.GetRequiredService<FakeEmailService>();

    [Fact]
    public async Task RunAsync_SendsDueSoonAndOverdueOnce_RespectsEligibilityAndIdempotency()
    {
        // Africa/Cairo is UTC+2/UTC+3; 10:00 UTC -> same calendar date 2026-08-10
        var now = new DateTimeOffset(2026, 8, 10, 10, 0, 0, TimeSpan.Zero);
        _clock.SetUtcNow(now);
        var today = new DateOnly(2026, 8, 10);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<IInstallmentNotificationService>();

        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"inst_notif_{Guid.NewGuid():N}", isPublished: true);
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"IN_{Guid.NewGuid():N}");
        var plan = new PricingPlan
        {
            Id = Guid.NewGuid(),
            CourseId = course.Id,
            Type = PricingPlanType.Full,
            Price = 3000m,
            InstallmentsCount = 1,
            IsActive = true
        };
        db.PricingPlans.Add(plan);
        await db.SaveChangesAsync();

        var stActive = await EnrollmentTestData.SeedStudentUserAsync(db, $"in_act_{Guid.NewGuid():N}@e.a");
        var stCancelled = await EnrollmentTestData.SeedStudentUserAsync(db, $"in_can_{Guid.NewGuid():N}@e.a");

        var activeEnrollment = await EnrollmentTestData.SeedEnrollmentAsync(
            db, stActive.Id, cohort.Id, plan.Id, EnrollmentStatus.Active);
        var cancelledEnrollment = await EnrollmentTestData.SeedEnrollmentAsync(
            db, stCancelled.Id, cohort.Id, plan.Id, EnrollmentStatus.Cancelled);

        // Eligible DueSoon: Pending, due in 3 days, unpaid
        var instDueIn3Days = await EnrollmentTestData.SeedInstallmentAsync(
            db, activeEnrollment.Id, sequence: 1, dueDate: today.AddDays(3),
            amount: 1000m, paidAmount: 200m, status: InstallmentStatus.Pending);

        // Not eligible DueSoon: due in 4 days (> leadDays=3), due today (== today)
        var instDueIn4Days = await EnrollmentTestData.SeedInstallmentAsync(
            db, activeEnrollment.Id, sequence: 2, dueDate: today.AddDays(4),
            amount: 1000m, paidAmount: 0m, status: InstallmentStatus.Pending);
        var instDueToday = await EnrollmentTestData.SeedInstallmentAsync(
            db, activeEnrollment.Id, sequence: 3, dueDate: today,
            amount: 1000m, paidAmount: 0m, status: InstallmentStatus.Pending);

        // Eligible Overdue: Overdue, unpaid
        var instOverdue = await EnrollmentTestData.SeedInstallmentAsync(
            db, activeEnrollment.Id, sequence: 4, dueDate: today.AddDays(-2),
            amount: 500m, paidAmount: 0m, status: InstallmentStatus.Overdue);

        // Not eligible: Paid, Waived, Cancelled enrollment
        var instPaid = await EnrollmentTestData.SeedInstallmentAsync(
            db, activeEnrollment.Id, sequence: 5, dueDate: today.AddDays(2),
            amount: 1000m, paidAmount: 1000m, status: InstallmentStatus.Paid);
        var instWaived = await EnrollmentTestData.SeedInstallmentAsync(
            db, activeEnrollment.Id, sequence: 6, dueDate: today.AddDays(2),
            amount: 1000m, paidAmount: 0m, status: InstallmentStatus.Waived);
        var instCancelled = await EnrollmentTestData.SeedInstallmentAsync(
            db, cancelledEnrollment.Id, sequence: 1, dueDate: today.AddDays(2),
            amount: 1000m, paidAmount: 0m, status: InstallmentStatus.Pending);

        _fakeEmail.Clear();

        var firstRun = await service.RunAsync();
        firstRun.DueSoonSent.Should().BeGreaterThanOrEqualTo(1);
        firstRun.OverdueSent.Should().BeGreaterThanOrEqualTo(1);

        var notifications = await db.Notifications.AsNoTracking()
            .Where(n => n.UserId == stActive.Id || n.UserId == stCancelled.Id)
            .ToListAsync();

        notifications.Should().HaveCount(2);
        notifications.Should().ContainSingle(n =>
            n.Type == NotificationType.InstallmentDueSoon &&
            n.RelatedEntityId == instDueIn3Days.Id &&
            n.UserId == stActive.Id);
        notifications.Should().ContainSingle(n =>
            n.Type == NotificationType.InstallmentOverdue &&
            n.RelatedEntityId == instOverdue.Id &&
            n.UserId == stActive.Id);

        notifications.Select(n => n.RelatedEntityId).Should().NotContain(new Guid?[]
        {
            instDueIn4Days.Id,
            instDueToday.Id,
            instPaid.Id,
            instWaived.Id,
            instCancelled.Id
        });

        _fakeEmail.SentEmails.Where(e => e.To == stActive.Email).Should().HaveCount(2);
        _fakeEmail.SentEmails.Should().NotContain(e => e.To == stCancelled.Email);

        // Second run is 100% idempotent
        _fakeEmail.Clear();
        var secondRun = await service.RunAsync();
        secondRun.DueSoonSent.Should().Be(0);
        secondRun.OverdueSent.Should().Be(0);
        _fakeEmail.SentEmails.Should().BeEmpty();
    }
}

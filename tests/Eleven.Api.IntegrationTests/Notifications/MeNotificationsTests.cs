using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Notifications.DTOs;
using Eleven.Domain.Constants;
using Eleven.Domain.Notifications;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Notifications;

[Collection("IntegrationTests")]
public class MeNotificationsTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory = factory;
    private readonly HttpClient _client = factory.CreateClient();
    private readonly IConfiguration _config = factory.Services.GetRequiredService<IConfiguration>();
    private readonly FakeDateTimeProvider _clock = factory.Services.GetRequiredService<FakeDateTimeProvider>();

    private string BuildJwt(Guid userId, string email, string role)
    {
        var jwt = _config.GetSection("Jwt");
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt["Key"]!));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Email, email),
            new(ClaimTypes.Role, role)
        };

        var token = new JwtSecurityToken(
            issuer: jwt["Issuer"],
            audience: jwt["Audience"],
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private void AuthorizeAs(Guid userId, string email, string role = Roles.Student)
    {
        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", BuildJwt(userId, email, role));
    }

    [Fact]
    public async Task MeNotifications_OrderingFilteringSingleReadIdempotencyAndReadAllIsolation()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var u1 = await EnrollmentTestData.SeedStudentUserAsync(db, $"mn1_{Guid.NewGuid():N}@e.a");
        var u2 = await EnrollmentTestData.SeedStudentUserAsync(db, $"mn2_{Guid.NewGuid():N}@e.a");

        var t0 = new DateTimeOffset(2026, 6, 10, 10, 0, 0, TimeSpan.Zero);
        var nUnreadOld = await NotificationTestData.SeedNotificationAsync(
            db, u1.Id, "Unread Old", "M1", isRead: false, createdAt: t0);
        var nUnreadNew = await NotificationTestData.SeedNotificationAsync(
            db, u1.Id, "Unread New", "M2", isRead: false, createdAt: t0.AddMinutes(5));
        var nReadOld = await NotificationTestData.SeedNotificationAsync(
            db, u1.Id, "Read Old", "M3", isRead: true, readAt: t0, createdAt: t0.AddMinutes(1));
        var nReadNew = await NotificationTestData.SeedNotificationAsync(
            db, u1.Id, "Read New", "M4", isRead: true, readAt: t0.AddMinutes(2), createdAt: t0.AddMinutes(10));

        var nOtherUser = await NotificationTestData.SeedNotificationAsync(
            db, u2.Id, "Other User", "M5", isRead: false, createdAt: t0.AddMinutes(20));

        // 1. Anonymous -> 401
        _client.DefaultRequestHeaders.Authorization = null;
        (await _client.GetAsync("/api/v1/me/notifications")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await _client.PatchAsync($"/api/v1/me/notifications/{nUnreadOld.Id}/read", null))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await _client.PostAsync("/api/v1/me/notifications/read-all", null))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var previousNow = _clock.UtcNowOffset;
        try
        {
            var markTime = t0.AddHours(1);
            _clock.SetUtcNow(markTime);
            AuthorizeAs(u1.Id, u1.Email!);

            // 2. Ordering: unread first (newest -> oldest), then read (newest -> oldest)
            var inbox = await _client.GetFromJsonAsync<StudentNotificationsResponse>("/api/v1/me/notifications");
            inbox!.TotalCount.Should().Be(4);
            inbox.UnreadCount.Should().Be(2);
            inbox.Items.Select(i => i.Id).Should().ContainInOrder(
                nUnreadNew.Id, nUnreadOld.Id, nReadNew.Id, nReadOld.Id);

            // 3. Filtering isRead=true still reports total UnreadCount = 2
            var readOnly = await _client.GetFromJsonAsync<StudentNotificationsResponse>(
                "/api/v1/me/notifications?isRead=true");
            readOnly!.TotalCount.Should().Be(2);
            readOnly.UnreadCount.Should().Be(2);
            readOnly.Items.Select(i => i.Id).Should().ContainInOrder(nReadNew.Id, nReadOld.Id);

            // 4. Mark single notification read -> sets IsRead + ReadAt; calling again keeps original ReadAt
            var patch1 = await _client.PatchAsync($"/api/v1/me/notifications/{nUnreadOld.Id}/read", null);
            patch1.StatusCode.Should().Be(HttpStatusCode.NoContent);

            var dbItem = await db.Notifications.AsNoTracking().FirstAsync(n => n.Id == nUnreadOld.Id);
            dbItem.IsRead.Should().BeTrue();
            dbItem.ReadAt.Should().Be(markTime);

            _clock.Advance(TimeSpan.FromHours(1));
            var patch2 = await _client.PatchAsync($"/api/v1/me/notifications/{nUnreadOld.Id}/read", null);
            patch2.StatusCode.Should().Be(HttpStatusCode.NoContent);
            (await db.Notifications.AsNoTracking().FirstAsync(n => n.Id == nUnreadOld.Id))
                .ReadAt.Should().Be(markTime);

            // 5. Marking another user's notification -> 404
            (await _client.PatchAsync($"/api/v1/me/notifications/{nOtherUser.Id}/read", null))
                .StatusCode.Should().Be(HttpStatusCode.NotFound);

            // 6. read-all marks u1's remaining unread notifications without affecting u2's
            var readAllRes = await _client.PostAsync("/api/v1/me/notifications/read-all", null);
            readAllRes.StatusCode.Should().Be(HttpStatusCode.NoContent);

            (await db.Notifications.AsNoTracking().CountAsync(n => n.UserId == u1.Id && !n.IsRead)).Should().Be(0);
            (await db.Notifications.AsNoTracking().FirstAsync(n => n.Id == nOtherUser.Id)).IsRead.Should().BeFalse();
        }
        finally
        {
            _clock.SetUtcNow(previousNow);
        }
    }
}

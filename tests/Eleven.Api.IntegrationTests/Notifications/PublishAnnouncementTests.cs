using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Notifications.DTOs;
using Eleven.Domain.Constants;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Entities;
using Eleven.Domain.Notifications;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Notifications;

[Collection("IntegrationTests")]
public class PublishAnnouncementTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory = factory;
    private readonly HttpClient _client = factory.CreateClient();
    private readonly IConfiguration _config = factory.Services.GetRequiredService<IConfiguration>();
    private readonly FakeEmailService _fakeEmail = factory.Services.GetRequiredService<FakeEmailService>();

    private string BuildJwt(Guid userId, string email, string role, params string[] permissions)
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
        claims.AddRange(permissions.Select(p => new Claim("permission", p)));

        var token = new JwtSecurityToken(
            issuer: jwt["Issuer"],
            audience: jwt["Audience"],
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private void AuthorizeAs(Guid userId, string email, string role, params string[] permissions)
    {
        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", BuildJwt(userId, email, role, permissions));
    }

    [Fact]
    public async Task PublishAnnouncement_AllCohortRoleEmailIsolationAndDuplicateGuard()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"pub_ann_{Guid.NewGuid():N}", isPublished: false);
        var cohort1 = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"PA1_{Guid.NewGuid():N}");
        var cohort2 = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"PA2_{Guid.NewGuid():N}");
        var plan = new PricingPlan
        {
            Id = Guid.NewGuid(),
            CourseId = course.Id,
            Type = PricingPlanType.Full,
            Price = 1000m,
            InstallmentsCount = 1,
            IsActive = true
        };
        db.PricingPlans.Add(plan);
        await db.SaveChangesAsync();

        var activeSt = await EnrollmentTestData.SeedStudentUserAsync(db, $"pa_act_{Guid.NewGuid():N}@e.a");
        var cancelledSt = await EnrollmentTestData.SeedStudentUserAsync(db, $"pa_can_{Guid.NewGuid():N}@e.a");
        var otherCohortSt = await EnrollmentTestData.SeedStudentUserAsync(db, $"pa_oth_{Guid.NewGuid():N}@e.a");
        var inactiveUser = await EnrollmentTestData.SeedStudentUserAsync(db, $"pa_inact_{Guid.NewGuid():N}@e.a");
        inactiveUser.IsActive = false;
        var deletedUser = await EnrollmentTestData.SeedStudentUserAsync(db, $"pa_del_{Guid.NewGuid():N}@e.a");
        deletedUser.IsDeleted = true;
        deletedUser.DeletedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();

        await EnrollmentTestData.SeedEnrollmentAsync(db, activeSt.Id, cohort1.Id, plan.Id, EnrollmentStatus.Active);
        await EnrollmentTestData.SeedEnrollmentAsync(db, cancelledSt.Id, cohort1.Id, plan.Id, EnrollmentStatus.Cancelled);
        await EnrollmentTestData.SeedEnrollmentAsync(db, otherCohortSt.Id, cohort2.Id, plan.Id, EnrollmentStatus.Active);

        var (instUser, _) = await PortalTestData.CreateInstructorUserAsync(db, $"pa_inst_{Guid.NewGuid():N}@e.a");

        // 1. Auth checks: 401 anonymous, 403 Student
        var draftAll = await NotificationTestData.SeedAnnouncementAsync(db, "All News", "Hello all");
        _client.DefaultRequestHeaders.Authorization = null;
        (await _client.PostAsync($"/api/v1/admin/announcements/{draftAll.Id}/publish", null))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        AuthorizeAs(activeSt.Id, activeSt.Email!, Roles.Student);
        (await _client.PostAsync($"/api/v1/admin/announcements/{draftAll.Id}/publish", null))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        AuthorizeAs(Guid.NewGuid(), "admin@e.a", Roles.Admin, Permissions.AnnouncementsWrite);

        // 2. Publish Cohort announcement -> ONLY activeSt notified + emailed
        _fakeEmail.Clear();
        var draftCohort = await NotificationTestData.SeedAnnouncementAsync(
            db, "Cohort News", "Cohort update", AnnouncementAudienceType.Cohort, cohort1.Id);
        var cohortRes = await _client.PostAsync($"/api/v1/admin/announcements/{draftCohort.Id}/publish", null);
        cohortRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var cohortPub = await cohortRes.Content.ReadFromJsonAsync<PublishAnnouncementResponse>();
        cohortPub!.RecipientsCount.Should().Be(1);

        var cohortNotifs = await db.Notifications.AsNoTracking()
            .Where(n => n.RelatedEntityId == draftCohort.Id)
            .ToListAsync();
        cohortNotifs.Should().ContainSingle(n => n.UserId == activeSt.Id);
        _fakeEmail.SentEmails.Should().ContainSingle(e => e.To == activeSt.Email);

        // 3. Re-publishing returns 409 Announcement.AlreadyPublished and creates NO duplicates
        var repubRes = await _client.PostAsync($"/api/v1/admin/announcements/{draftCohort.Id}/publish", null);
        repubRes.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await repubRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title
            .Should().Be(NotificationErrors.AnnouncementAlreadyPublished);
        (await db.Notifications.CountAsync(n => n.RelatedEntityId == draftCohort.Id)).Should().Be(1);

        // 4. Publish All -> includes activeSt and instUser, excludes inactiveUser & deletedUser
        _fakeEmail.Clear();
        var allRes = await _client.PostAsync($"/api/v1/admin/announcements/{draftAll.Id}/publish", null);
        allRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var allNotifUserIds = await db.Notifications.AsNoTracking()
            .Where(n => n.RelatedEntityId == draftAll.Id)
            .Select(n => n.UserId)
            .ToListAsync();
        allNotifUserIds.Should().Contain([activeSt.Id, instUser.Id]);
        allNotifUserIds.Should().NotContain(inactiveUser.Id);
        allNotifUserIds.Should().NotContain(deletedUser.Id);

        // 5. Publish Role = Instructor with FakeEmailService.ShouldThrow = true -> still 200 & in-app persisted
        var draftRole = await NotificationTestData.SeedAnnouncementAsync(
            db, "Instructor Note", "Meeting at 5", AnnouncementAudienceType.Role, null, Roles.Instructor);
        _fakeEmail.Clear();
        _fakeEmail.ShouldThrow = true;
        try
        {
            var roleRes = await _client.PostAsync($"/api/v1/admin/announcements/{draftRole.Id}/publish", null);
            roleRes.StatusCode.Should().Be(HttpStatusCode.OK);
            var roleNotifUsers = await db.Notifications.AsNoTracking()
                .Where(n => n.RelatedEntityId == draftRole.Id)
                .Select(n => n.UserId)
                .ToListAsync();
            roleNotifUsers.Should().Contain(instUser.Id);
            roleNotifUsers.Should().NotContain(activeSt.Id);
        }
        finally
        {
            _fakeEmail.ShouldThrow = false;
        }
    }
}

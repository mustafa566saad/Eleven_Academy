using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Notifications.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Entities;
using Eleven.Domain.Notifications;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Notifications;

[Collection("IntegrationTests")]
public class MeAnnouncementsTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory = factory;
    private readonly HttpClient _client = factory.CreateClient();
    private readonly IConfiguration _config = factory.Services.GetRequiredService<IConfiguration>();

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
    public async Task MeAnnouncements_Unauthenticated_Returns401()
    {
        _client.DefaultRequestHeaders.Authorization = null;
        var res = await _client.GetAsync("/api/v1/me/announcements");
        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task MeAnnouncements_VisibilityAndCohortFilter_EnforcedCorrectly()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var student = await EnrollmentTestData.SeedStudentUserAsync(db, $"ma_{Guid.NewGuid():N}@e.a");
        var studentRole = await db.Roles.FirstAsync(r => r.Name == Roles.Student);
        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = student.Id, RoleId = studentRole.Id });

        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"ma_c_{Guid.NewGuid():N}", isPublished: true);
        var cohortActive = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"MA_A_{Guid.NewGuid():N}");
        var cohortCompleted = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"MA_C_{Guid.NewGuid():N}");
        var cohortCancelled = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"MA_X_{Guid.NewGuid():N}");
        var cohortOther = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"MA_O_{Guid.NewGuid():N}");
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

        await EnrollmentTestData.SeedEnrollmentAsync(db, student.Id, cohortActive.Id, plan.Id, EnrollmentStatus.Active);
        await EnrollmentTestData.SeedEnrollmentAsync(db, student.Id, cohortCompleted.Id, plan.Id, EnrollmentStatus.Completed);
        await EnrollmentTestData.SeedEnrollmentAsync(db, student.Id, cohortCancelled.Id, plan.Id, EnrollmentStatus.Cancelled);

        var t0 = new DateTimeOffset(2026, 6, 15, 10, 0, 0, TimeSpan.Zero);

        var aAll = await NotificationTestData.SeedAnnouncementAsync(
            db, "All Published", "B1", AnnouncementAudienceType.All, isPublished: true, publishedAt: t0);
        var aDraft = await NotificationTestData.SeedAnnouncementAsync(
            db, "Draft Hidden", "B2", AnnouncementAudienceType.All, isPublished: false);
        var aActiveCohort = await NotificationTestData.SeedAnnouncementAsync(
            db, "Active Cohort Published", "B3", AnnouncementAudienceType.Cohort, cohortActive.Id, isPublished: true, publishedAt: t0.AddMinutes(5));
        var aCompletedCohort = await NotificationTestData.SeedAnnouncementAsync(
            db, "Completed Cohort Published", "B4", AnnouncementAudienceType.Cohort, cohortCompleted.Id, isPublished: true, publishedAt: t0.AddMinutes(10));
        var aCancelledCohort = await NotificationTestData.SeedAnnouncementAsync(
            db, "Cancelled Cohort Hidden", "B5", AnnouncementAudienceType.Cohort, cohortCancelled.Id, isPublished: true, publishedAt: t0.AddMinutes(15));
        var aOtherCohort = await NotificationTestData.SeedAnnouncementAsync(
            db, "Other Cohort Hidden", "B6", AnnouncementAudienceType.Cohort, cohortOther.Id, isPublished: true, publishedAt: t0.AddMinutes(20));
        var aStudentRole = await NotificationTestData.SeedAnnouncementAsync(
            db, "Student Role Published", "B7", AnnouncementAudienceType.Role, audienceRoleName: Roles.Student, isPublished: true, publishedAt: t0.AddMinutes(25));
        var aInstructorRole = await NotificationTestData.SeedAnnouncementAsync(
            db, "Instructor Role Hidden", "B8", AnnouncementAudienceType.Role, audienceRoleName: Roles.Instructor, isPublished: true, publishedAt: t0.AddMinutes(30));

        AuthorizeAs(student.Id, student.Email!, Roles.Student);

        var feedRes = await _client.GetAsync("/api/v1/me/announcements?pageSize=50");
        feedRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var feed = await feedRes.Content.ReadFromJsonAsync<PagedResult<StudentAnnouncementItemDto>>();
        feed.Should().NotBeNull();

        var ids = feed!.Items.Select(x => x.Id).ToList();
        ids.Should().ContainInOrder(aStudentRole.Id, aCompletedCohort.Id, aActiveCohort.Id, aAll.Id);
        ids.Should().NotContain(new[] { aDraft.Id, aCancelledCohort.Id, aOtherCohort.Id, aInstructorRole.Id });

        // ?cohortId= for enrolled cohort returns only that cohort's announcements
        var enrolledRes = await _client.GetAsync($"/api/v1/me/announcements?cohortId={cohortActive.Id}");
        enrolledRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var enrolledFeed = await enrolledRes.Content.ReadFromJsonAsync<PagedResult<StudentAnnouncementItemDto>>();
        enrolledFeed!.Items.Select(x => x.Id).Should().Equal(aActiveCohort.Id);

        // ?cohortId= for non-enrolled cohort returns empty list (never leaks)
        var nonEnrolledRes = await _client.GetAsync($"/api/v1/me/announcements?cohortId={cohortOther.Id}");
        nonEnrolledRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var nonEnrolledFeed = await nonEnrolledRes.Content.ReadFromJsonAsync<PagedResult<StudentAnnouncementItemDto>>();
        nonEnrolledFeed!.Items.Should().BeEmpty();
        nonEnrolledFeed.TotalCount.Should().Be(0);
    }
}

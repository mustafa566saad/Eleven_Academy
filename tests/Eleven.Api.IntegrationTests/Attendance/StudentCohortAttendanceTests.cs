using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Attendance.DTOs;
using Eleven.Domain.Attendance;
using Eleven.Domain.Constants;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Attendance;

[Collection("IntegrationTests")]
public class StudentCohortAttendanceTests(CustomWebApplicationFactory factory)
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

    private void AuthorizeAs(Guid userId, string email)
    {
        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", BuildJwt(userId, email, Roles.Student));
    }

    private static async Task<(Guid CohortId, Guid PlanId)> SeedCohortAndPlanAsync(ElevenDbContext db)
    {
        var course = await CatalogTestData.SeedCourseAsync(
            db,
            slug: $"att_me_{Guid.NewGuid():N}",
            isPublished: false);
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"ME_{Guid.NewGuid():N}");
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
        return (cohort.Id, plan.Id);
    }

    [Fact]
    public async Task GetMyAttendance_OwnRecordsOnly_MatchesT7Math_ExcludesNotesAndMarkedBy_AndFiltersRange()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var (cohortId, planId) = await SeedCohortAndPlanAsync(db);
        var (s1, _) = await AttendanceTestData.SeedActiveStudentEnrollmentAsync(db, cohortId, planId: planId);
        var (s2, _) = await AttendanceTestData.SeedActiveStudentEnrollmentAsync(db, cohortId, planId: planId);
        var (s3, _) = await AttendanceTestData.SeedActiveStudentEnrollmentAsync(db, cohortId, planId: planId);

        var d1 = new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);
        var d2 = new DateTimeOffset(2026, 6, 5, 10, 0, 0, TimeSpan.Zero);
        var d3 = new DateTimeOffset(2026, 6, 10, 10, 0, 0, TimeSpan.Zero);
        var d4 = new DateTimeOffset(2026, 6, 15, 10, 0, 0, TimeSpan.Zero);

        var sess1 = await AttendanceTestData.SeedLiveSessionAsync(db, cohortId, d1, title: "Session 1");
        var sess2 = await AttendanceTestData.SeedLiveSessionAsync(db, cohortId, d2, title: "Session 2");
        var sess3 = await AttendanceTestData.SeedInPersonSessionAsync(db, cohortId, d3, title: "Session 3");
        var sess4 = await AttendanceTestData.SeedLiveSessionAsync(db, cohortId, d4, title: "Session 4");
        var recorded = await AttendanceTestData.SeedRecordedSessionAsync(db, cohortId, d2, title: "Recorded");

        // Same T7 example:
        // S1: P, P, L, A -> 75.00
        await AttendanceTestData.SeedRecordAsync(
            db, sess1.Id, s1.Id, AttendanceStatus.Present, notes: "Confidential instructor note", markedBy: "inst-secret");
        await AttendanceTestData.SeedRecordAsync(db, sess2.Id, s1.Id, AttendanceStatus.Present);
        await AttendanceTestData.SeedRecordAsync(db, sess3.Id, s1.Id, AttendanceStatus.Late);
        await AttendanceTestData.SeedRecordAsync(db, sess4.Id, s1.Id, AttendanceStatus.Absent);
        await AttendanceTestData.SeedRecordAsync(db, recorded.Id, s1.Id, AttendanceStatus.Absent);

        // S2: P, E, E, A -> 50.00
        await AttendanceTestData.SeedRecordAsync(db, sess1.Id, s2.Id, AttendanceStatus.Present);
        await AttendanceTestData.SeedRecordAsync(db, sess2.Id, s2.Id, AttendanceStatus.Excused);
        await AttendanceTestData.SeedRecordAsync(db, sess3.Id, s2.Id, AttendanceStatus.Excused);
        await AttendanceTestData.SeedRecordAsync(db, sess4.Id, s2.Id, AttendanceStatus.Absent);

        // S3: E -> null
        await AttendanceTestData.SeedRecordAsync(db, sess1.Id, s3.Id, AttendanceStatus.Excused);

        // 1. S1 sees only S1's 4 trackable records, summary = 75.00, NO notes or markedBy in JSON
        AuthorizeAs(s1.Id, s1.Email!);
        var s1Res = await _client.GetAsync($"/api/v1/me/cohorts/{cohortId}/attendance");
        s1Res.StatusCode.Should().Be(HttpStatusCode.OK);
        var rawJson = await s1Res.Content.ReadAsStringAsync();

        rawJson.Should().NotContain("Confidential instructor note");
        rawJson.Should().NotContain("inst-secret");

        using (var doc = JsonDocument.Parse(rawJson))
        {
            var firstItem = doc.RootElement.GetProperty("items")[0];
            firstItem.TryGetProperty("notes", out _).Should().BeFalse();
            firstItem.TryGetProperty("markedBy", out _).Should().BeFalse();
            firstItem.TryGetProperty("updatedBy", out _).Should().BeFalse();
        }

        var s1Dto = JsonSerializer.Deserialize<StudentCohortAttendanceDto>(
            rawJson,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        s1Dto!.Items.Should().HaveCount(4);
        s1Dto.Items.Select(i => i.SessionId).Should().ContainInOrder(sess1.Id, sess2.Id, sess3.Id, sess4.Id);
        s1Dto.Summary.Should().Be(new StudentAttendanceSummaryBlockDto(2, 1, 1, 0, 75.00m));

        // 2. S1 with from/to range (d3..d4 -> Late + Absent -> 50.00)
        var fromStr = Uri.EscapeDataString(d3.ToString("O"));
        var toStr = Uri.EscapeDataString(d4.ToString("O"));
        var filteredRes = await _client.GetAsync(
            $"/api/v1/me/cohorts/{cohortId}/attendance?from={fromStr}&to={toStr}");
        filteredRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var filteredDto = await filteredRes.Content.ReadFromJsonAsync<StudentCohortAttendanceDto>();
        filteredDto!.Items.Select(i => i.SessionId).Should().ContainInOrder(sess3.Id, sess4.Id);
        filteredDto.Summary.Should().Be(new StudentAttendanceSummaryBlockDto(0, 1, 1, 0, 50.00m));

        // 3. S2 sees only S2's records and summary = 50.00
        AuthorizeAs(s2.Id, s2.Email!);
        var s2Dto = await _client.GetFromJsonAsync<StudentCohortAttendanceDto>(
            $"/api/v1/me/cohorts/{cohortId}/attendance");
        s2Dto!.Items.Should().HaveCount(4);
        s2Dto.Summary.Should().Be(new StudentAttendanceSummaryBlockDto(1, 1, 0, 2, 50.00m));

        // 4. S3 sees only S3's 1 Excused record and summary percentage = null
        AuthorizeAs(s3.Id, s3.Email!);
        var s3Dto = await _client.GetFromJsonAsync<StudentCohortAttendanceDto>(
            $"/api/v1/me/cohorts/{cohortId}/attendance");
        s3Dto!.Items.Should().HaveCount(1);
        s3Dto.Summary.Should().Be(new StudentAttendanceSummaryBlockDto(0, 0, 0, 1, null));
    }

    [Fact]
    public async Task GetMyAttendance_AccessRulesOverdueAndAnonymousChecks()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var (cohortId, planId) = await SeedCohortAndPlanAsync(db);
        var (otherCohortId, _) = await SeedCohortAndPlanAsync(db);

        var session = await AttendanceTestData.SeedLiveSessionAsync(
            db, cohortId, new DateTimeOffset(2026, 7, 1, 10, 0, 0, TimeSpan.Zero));

        // Enrolled Active but with an overdue unpaid past-due installment (payment block switch is OFF by default)
        var (overdueStudent, overdueEnrollment) = await AttendanceTestData.SeedActiveStudentEnrollmentAsync(
            db, cohortId, planId: planId);
        await EnrollmentTestData.SeedInstallmentAsync(
            db,
            overdueEnrollment.Id,
            sequence: 1,
            dueDate: DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-60)),
            amount: 1000m,
            paidAmount: 0m,
            status: InstallmentStatus.Overdue);
        await AttendanceTestData.SeedRecordAsync(db, session.Id, overdueStudent.Id, AttendanceStatus.Present);

        // Cancelled student
        var cancelledStudent = await EnrollmentTestData.SeedStudentUserAsync(
            db, $"cancelled_{Guid.NewGuid():N}@eleven.academy");
        await EnrollmentTestData.SeedEnrollmentAsync(
            db, cancelledStudent.Id, cohortId, planId, EnrollmentStatus.Cancelled);

        // Not enrolled user
        var stranger = await EnrollmentTestData.SeedStudentUserAsync(
            db, $"stranger_{Guid.NewGuid():N}@eleven.academy");

        // 1. Anonymous -> 401
        _client.DefaultRequestHeaders.Authorization = null;
        (await _client.GetAsync($"/api/v1/me/cohorts/{cohortId}/attendance"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // 2. Not enrolled -> 403 Access.NotEnrolled
        AuthorizeAs(stranger.Id, stranger.Email!);
        var notEnrolledRes = await _client.GetAsync($"/api/v1/me/cohorts/{cohortId}/attendance");
        notEnrolledRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await notEnrolledRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title
            .Should().Be("Access.NotEnrolled");

        // 3. Cancelled enrollment -> 403 Access.NotActive
        AuthorizeAs(cancelledStudent.Id, cancelledStudent.Email!);
        var cancelledRes = await _client.GetAsync($"/api/v1/me/cohorts/{cohortId}/attendance");
        cancelledRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await cancelledRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title
            .Should().Be("Access.NotActive");

        // 4. Overdue student still gets 200 (EnforcePaymentBlock is OFF by default)
        AuthorizeAs(overdueStudent.Id, overdueStudent.Email!);
        var overdueRes = await _client.GetAsync($"/api/v1/me/cohorts/{cohortId}/attendance");
        overdueRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var overdueDto = await overdueRes.Content.ReadFromJsonAsync<StudentCohortAttendanceDto>();
        overdueDto!.Items.Should().HaveCount(1);

        // 5. Same student calling another cohort's id -> 403 Access.NotEnrolled
        var otherCohortRes = await _client.GetAsync($"/api/v1/me/cohorts/{otherCohortId}/attendance");
        otherCohortRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await otherCohortRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title
            .Should().Be("Access.NotEnrolled");
    }
}

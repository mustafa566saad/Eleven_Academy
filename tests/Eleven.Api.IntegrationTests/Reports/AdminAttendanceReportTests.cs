using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Reports.DTOs;
using Eleven.Domain.Attendance;
using Eleven.Domain.Constants;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Enums;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Reports;

[Collection("IntegrationTests")]
public class AdminAttendanceReportTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory = factory;
    private readonly HttpClient _client = factory.CreateClient();
    private readonly IConfiguration _config = factory.Services.GetRequiredService<IConfiguration>();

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

    private static async Task ResetAttendanceAsync(ElevenDbContext db)
    {
        await db.AttendanceRecords.IgnoreQueryFilters().ExecuteDeleteAsync();
    }

    [Fact]
    public async Task GetAttendanceReport_AuthAndValidationChecks_ReturnExpectedErrors()
    {
        _client.DefaultRequestHeaders.Authorization = null;
        (await _client.GetAsync("/api/v1/admin/reports/attendance")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        AuthorizeAs(Guid.NewGuid(), "st@e.a", Roles.Student);
        (await _client.GetAsync("/api/v1/admin/reports/attendance")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        AuthorizeAs(Guid.NewGuid(), "admin@e.a", Roles.Admin, Permissions.ReportsView);
        (await _client.GetAsync("/api/v1/admin/reports/attendance?from=2026-04-10&to=2026-04-01"))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task GetAttendanceReport_CalculatesExactRatesAndExcludesCancelledAndRecorded()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        await ResetAttendanceAsync(db);

        var course = await ReportsTestData.SeedCourseAsync(db, $"att_c_{Guid.NewGuid():N}", titleEn: "Algorithms", titleAr: "الخوارزميات");
        var coh1 = await ReportsTestData.SeedCohortAsync(db, course.Id, "ATT-A", CohortStatus.InProgress);
        var coh2 = await ReportsTestData.SeedCohortAsync(db, course.Id, "ATT-B", CohortStatus.Open);
        var plan = await ReportsTestData.SeedPricingPlanAsync(db, course.Id);

        var sActive = await ReportsTestData.SeedStudentAsync(db, $"as1_{Guid.NewGuid():N}@e.a");
        var sCancelled = await ReportsTestData.SeedStudentAsync(db, $"as2_{Guid.NewGuid():N}@e.a");
        var sExcusedOnly = await ReportsTestData.SeedStudentAsync(db, $"as3_{Guid.NewGuid():N}@e.a");

        await ReportsTestData.SeedEnrollmentAsync(db, sActive.Id, coh1.Id, plan.Id, EnrollmentStatus.Active);
        await ReportsTestData.SeedEnrollmentAsync(db, sCancelled.Id, coh1.Id, plan.Id, EnrollmentStatus.Cancelled);
        await ReportsTestData.SeedEnrollmentAsync(db, sExcusedOnly.Id, coh2.Id, plan.Id, EnrollmentStatus.Active);

        // coh1 sessions: Live on Mar 10, InPerson on Mar 20, Recorded on Mar 15 (excluded)
        var sess1 = await ReportsTestData.SeedSessionAsync(db, coh1.Id, SessionType.Live, new DateTimeOffset(2026, 3, 10, 10, 0, 0, TimeSpan.Zero));
        var sess2 = await ReportsTestData.SeedSessionAsync(db, coh1.Id, SessionType.InPerson, new DateTimeOffset(2026, 3, 20, 10, 0, 0, TimeSpan.Zero));
        var sessRec = await ReportsTestData.SeedSessionAsync(db, coh1.Id, SessionType.Recorded, new DateTimeOffset(2026, 3, 15, 10, 0, 0, TimeSpan.Zero));

        // sActive in coh1: Present (sess1), Late (sess2), Absent in sessRec (excluded)
        // Also let's add a 3rd Live session on Mar 25 where sActive is Absent -> P=1, L=1, A=1 => (1+1)/3 = 66.67%
        var sess3 = await ReportsTestData.SeedSessionAsync(db, coh1.Id, SessionType.Live, new DateTimeOffset(2026, 3, 25, 10, 0, 0, TimeSpan.Zero));
        await ReportsTestData.SeedAttendanceAsync(db, sess1.Id, sActive.Id, AttendanceStatus.Present);
        await ReportsTestData.SeedAttendanceAsync(db, sess2.Id, sActive.Id, AttendanceStatus.Late);
        await ReportsTestData.SeedAttendanceAsync(db, sess3.Id, sActive.Id, AttendanceStatus.Absent);
        await ReportsTestData.SeedAttendanceAsync(db, sessRec.Id, sActive.Id, AttendanceStatus.Absent);

        // sCancelled in coh1: Present in sess1 (excluded because Cancelled)
        await ReportsTestData.SeedAttendanceAsync(db, sess1.Id, sCancelled.Id, AttendanceStatus.Present);

        // coh2: Excused-only -> percentage must be null
        var sess4 = await ReportsTestData.SeedSessionAsync(db, coh2.Id, SessionType.Live, new DateTimeOffset(2026, 3, 12, 10, 0, 0, TimeSpan.Zero));
        await ReportsTestData.SeedAttendanceAsync(db, sess4.Id, sExcusedOnly.Id, AttendanceStatus.Excused);

        AuthorizeAs(Guid.NewGuid(), "admin@e.a", Roles.Admin, Permissions.ReportsView);

        // 1. Unfiltered
        var all = await _client.GetFromJsonAsync<AttendanceReportResponse>("/api/v1/admin/reports/attendance?lang=en");
        all.Should().NotBeNull();
        all!.Overall.Should().Be(new AttendanceMetricsDto(1, 1, 1, 1, 66.67m));
        all.Cohorts.Should().HaveCount(2);
        all.Cohorts[0].Should().Be(new CohortAttendanceReportItemDto(coh1.Id, "ATT-A", "Algorithms", 1, 1, 1, 0, 66.67m));
        all.Cohorts[1].Should().Be(new CohortAttendanceReportItemDto(coh2.Id, "ATT-B", "Algorithms", 0, 0, 0, 1, null));

        // 2. Filter by cohortId + date range [2026-03-01, 2026-03-20] -> only sess1 (Present) + sess2 (Late) => 100.00%
        var filtered = await _client.GetFromJsonAsync<AttendanceReportResponse>(
            $"/api/v1/admin/reports/attendance?cohortId={coh1.Id}&from=2026-03-01&to=2026-03-20");
        filtered!.Overall.Should().Be(new AttendanceMetricsDto(1, 1, 0, 0, 100.00m));
        filtered.Cohorts.Should().ContainSingle();
        filtered.Cohorts[0].AttendancePercentage.Should().Be(100.00m);
    }
}

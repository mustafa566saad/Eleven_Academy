using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Reports.DTOs;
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
public class AdminEnrollmentsReportTests(CustomWebApplicationFactory factory)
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

    private static async Task ResetEnrollmentsAsync(ElevenDbContext db)
    {
        await db.PaymentAllocations.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Payments.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Installments.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.DiscountRedemptions.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Enrollments.IgnoreQueryFilters().ExecuteDeleteAsync();
    }

    [Fact]
    public async Task GetEnrollmentsReport_AuthAndValidationChecks_ReturnExpectedErrors()
    {
        _client.DefaultRequestHeaders.Authorization = null;
        (await _client.GetAsync("/api/v1/admin/reports/enrollments")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        AuthorizeAs(Guid.NewGuid(), "st@e.a", Roles.Student);
        (await _client.GetAsync("/api/v1/admin/reports/enrollments")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        AuthorizeAs(Guid.NewGuid(), "admin@e.a", Roles.Admin, Permissions.ReportsView);
        (await _client.GetAsync("/api/v1/admin/reports/enrollments?from=2026-06-10&to=2026-06-01"))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task GetEnrollmentsReport_FiltersAndLangFallback_ReturnExactCounts()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        await ResetEnrollmentsAsync(db);

        var c1 = await ReportsTestData.SeedCourseAsync(db, $"enr_c1_{Guid.NewGuid():N}", titleEn: "Course One", titleAr: "الدورة الأولى");
        var c2 = await ReportsTestData.SeedCourseAsync(db, $"enr_c2_{Guid.NewGuid():N}", titleEn: null, titleAr: "الدورة الثانية");

        var coh1 = await ReportsTestData.SeedCohortAsync(db, c1.Id, "C1-A", CohortStatus.Open);
        var coh2 = await ReportsTestData.SeedCohortAsync(db, c1.Id, "C1-B", CohortStatus.InProgress);
        var coh3 = await ReportsTestData.SeedCohortAsync(db, c2.Id, "C2-A", CohortStatus.Open);

        var p1 = await ReportsTestData.SeedPricingPlanAsync(db, c1.Id);
        var p2 = await ReportsTestData.SeedPricingPlanAsync(db, c2.Id);

        var s1 = await ReportsTestData.SeedStudentAsync(db, $"es1_{Guid.NewGuid():N}@e.a");
        var s2 = await ReportsTestData.SeedStudentAsync(db, $"es2_{Guid.NewGuid():N}@e.a");
        var s3 = await ReportsTestData.SeedStudentAsync(db, $"es3_{Guid.NewGuid():N}@e.a");

        // coh1: 2 Active (Feb 10, Mar 10), 1 Cancelled (Mar 15) -> total 3
        await ReportsTestData.SeedEnrollmentAsync(db, s1.Id, coh1.Id, p1.Id, EnrollmentStatus.Active, new DateTimeOffset(2026, 2, 10, 10, 0, 0, TimeSpan.Zero));
        await ReportsTestData.SeedEnrollmentAsync(db, s2.Id, coh1.Id, p1.Id, EnrollmentStatus.Active, new DateTimeOffset(2026, 3, 10, 10, 0, 0, TimeSpan.Zero));
        await ReportsTestData.SeedEnrollmentAsync(db, s3.Id, coh1.Id, p1.Id, EnrollmentStatus.Cancelled, new DateTimeOffset(2026, 3, 15, 10, 0, 0, TimeSpan.Zero));

        // coh2: 1 Suspended (Mar 05), 1 Completed (Mar 20) -> total 2
        await ReportsTestData.SeedEnrollmentAsync(db, s1.Id, coh2.Id, p1.Id, EnrollmentStatus.Suspended, new DateTimeOffset(2026, 3, 5, 10, 0, 0, TimeSpan.Zero));
        await ReportsTestData.SeedEnrollmentAsync(db, s2.Id, coh2.Id, p1.Id, EnrollmentStatus.Completed, new DateTimeOffset(2026, 3, 20, 10, 0, 0, TimeSpan.Zero));

        // coh3: 1 Active (Apr 01) -> total 1
        await ReportsTestData.SeedEnrollmentAsync(db, s1.Id, coh3.Id, p2.Id, EnrollmentStatus.Active, new DateTimeOffset(2026, 4, 1, 10, 0, 0, TimeSpan.Zero));

        AuthorizeAs(Guid.NewGuid(), "admin@e.a", Roles.Admin, Permissions.ReportsView);

        // 1. Unfiltered
        var allResp = await _client.GetAsync("/api/v1/admin/reports/enrollments?lang=en");
        allResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var all = await allResp.Content.ReadFromJsonAsync<EnrollmentsReportResponse>();
        all!.TotalEnrollments.Should().Be(6);
        all.StatusBreakdown.Should().Be(new EnrollmentStatusCountsDto(3, 1, 1, 1, 6));
        all.Items.Should().HaveCount(3);
        all.Items[0].Should().Be(new CohortEnrollmentReportItemDto(c1.Id, "Course One", coh1.Id, "C1-A", 2, 0, 0, 1, 3));
        all.Items[1].Should().Be(new CohortEnrollmentReportItemDto(c1.Id, "Course One", coh2.Id, "C1-B", 0, 1, 1, 0, 2));
        all.Items[2].Should().Be(new CohortEnrollmentReportItemDto(c2.Id, "الدورة الثانية", coh3.Id, "C2-A", 1, 0, 0, 0, 1));

        // 2. Filter by courseId
        var byCourse = await _client.GetFromJsonAsync<EnrollmentsReportResponse>(
            $"/api/v1/admin/reports/enrollments?courseId={c1.Id}");
        byCourse!.TotalEnrollments.Should().Be(5);
        byCourse.Items.Should().HaveCount(2);

        // 3. Filter by cohortId
        var byCohort = await _client.GetFromJsonAsync<EnrollmentsReportResponse>(
            $"/api/v1/admin/reports/enrollments?cohortId={coh2.Id}");
        byCohort!.TotalEnrollments.Should().Be(2);
        byCohort.StatusBreakdown.Should().Be(new EnrollmentStatusCountsDto(0, 1, 1, 0, 2));

        // 4. Filter by date range [2026-03-01, 2026-03-31]
        var byDates = await _client.GetFromJsonAsync<EnrollmentsReportResponse>(
            "/api/v1/admin/reports/enrollments?from=2026-03-01&to=2026-03-31");
        byDates!.TotalEnrollments.Should().Be(4);
        byDates.StatusBreakdown.Should().Be(new EnrollmentStatusCountsDto(1, 1, 1, 1, 4));
    }
}

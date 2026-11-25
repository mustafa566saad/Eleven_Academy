using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Application.Reports.DTOs;
using Eleven.Domain.Constants;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Enums;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Reports;

[Collection("IntegrationTests")]
public class AdminOverdueReportTests(CustomWebApplicationFactory factory)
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

    private static async Task ResetInstallmentsAsync(ElevenDbContext db)
    {
        await db.PaymentAllocations.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Payments.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Installments.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.DiscountRedemptions.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Enrollments.IgnoreQueryFilters().ExecuteDeleteAsync();
    }

    [Fact]
    public async Task GetOverdueReport_AuthAndValidationChecks_ReturnExpectedErrors()
    {
        _client.DefaultRequestHeaders.Authorization = null;
        (await _client.GetAsync("/api/v1/admin/reports/overdue")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        AuthorizeAs(Guid.NewGuid(), "st@e.a", Roles.Student);
        (await _client.GetAsync("/api/v1/admin/reports/overdue")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        AuthorizeAs(Guid.NewGuid(), "admin@e.a", Roles.Admin, Permissions.ReportsView);
        (await _client.GetAsync("/api/v1/admin/reports/overdue?minDaysOverdue=-1"))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task GetOverdueReport_FiltersOrderingAndExclusions_ReturnExactInstallments()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        await ResetInstallmentsAsync(db);

        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        var academyOpts = scope.ServiceProvider.GetRequiredService<IOptions<AcademyOptions>>();
        var today = AcademyDate.Today(clock.UtcNowOffset, academyOpts.Value.GetTimeZoneInfo());

        var course = await ReportsTestData.SeedCourseAsync(db, $"ovd_c_{Guid.NewGuid():N}");
        var coh1 = await ReportsTestData.SeedCohortAsync(db, course.Id, "OVD-1", CohortStatus.Open);
        var coh2 = await ReportsTestData.SeedCohortAsync(db, course.Id, "OVD-2", CohortStatus.InProgress);
        var plan = await ReportsTestData.SeedPricingPlanAsync(db, course.Id);

        var s1 = await ReportsTestData.SeedStudentAsync(db, $"ovd1_{Guid.NewGuid():N}@e.a", "Ali", "Hassan", "+201011111111");
        var s2 = await ReportsTestData.SeedStudentAsync(db, $"ovd2_{Guid.NewGuid():N}@e.a", "Sara", "Nabil", "+201022222222");

        var e1 = await ReportsTestData.SeedEnrollmentAsync(db, s1.Id, coh1.Id, plan.Id, EnrollmentStatus.Active);
        var e2 = await ReportsTestData.SeedEnrollmentAsync(db, s2.Id, coh2.Id, plan.Id, EnrollmentStatus.Suspended);
        var eCancelled = await ReportsTestData.SeedEnrollmentAsync(db, s2.Id, coh1.Id, plan.Id, EnrollmentStatus.Cancelled);

        // Overdue 1 (oldest): s1 in coh1, 15 days overdue, 1000 total, 250 paid -> 750 remaining
        var ov1 = await ReportsTestData.SeedInstallmentAsync(db, e1.Id, 1, today.AddDays(-15), 1000m, 250m, InstallmentStatus.Pending);
        // Overdue 2: s2 in coh2, 10 days overdue, 500 total, 0 paid -> 500 remaining
        var ov2 = await ReportsTestData.SeedInstallmentAsync(db, e2.Id, 1, today.AddDays(-10), 500m, 0m, InstallmentStatus.Overdue);
        // Overdue 3 (newest): s1 in coh1, 3 days overdue, 300 total, 0 paid -> 300 remaining
        var ov3 = await ReportsTestData.SeedInstallmentAsync(db, e1.Id, 2, today.AddDays(-3), 300m, 0m, InstallmentStatus.Pending);

        // Exclusions: due today, future, paid, waived, cancelled enrollment
        await ReportsTestData.SeedInstallmentAsync(db, e1.Id, 3, today, 400m, 0m, InstallmentStatus.Pending);
        await ReportsTestData.SeedInstallmentAsync(db, e1.Id, 4, today.AddDays(5), 400m, 0m, InstallmentStatus.Pending);
        await ReportsTestData.SeedInstallmentAsync(db, e1.Id, 5, today.AddDays(-20), 400m, 400m, InstallmentStatus.Paid);
        await ReportsTestData.SeedInstallmentAsync(db, e2.Id, 2, today.AddDays(-20), 400m, 0m, InstallmentStatus.Waived);
        await ReportsTestData.SeedInstallmentAsync(db, eCancelled.Id, 1, today.AddDays(-20), 999m, 0m, InstallmentStatus.Pending);

        AuthorizeAs(Guid.NewGuid(), "admin@e.a", Roles.Admin, Permissions.ReportsView);

        // 1. Unfiltered + pagination (pageSize=2)
        var page1 = await _client.GetFromJsonAsync<OverdueReportResponse>("/api/v1/admin/reports/overdue?page=1&pageSize=2");
        page1.Should().NotBeNull();
        page1!.TotalCount.Should().Be(3);
        page1.TotalOverdueAmount.Should().Be(1550.00m); // 750 + 500 + 300
        page1.Items.Should().HaveCount(2);
        page1.Items[0].InstallmentId.Should().Be(ov1.Id);
        page1.Items[0].RemainingAmount.Should().Be(750.00m);
        page1.Items[0].DaysOverdue.Should().Be(15);
        page1.Items[0].StudentEmail.Should().Be(s1.Email);
        page1.Items[0].StudentPhone.Should().Be("+201011111111");
        page1.Items[1].InstallmentId.Should().Be(ov2.Id);
        page1.Items[1].DaysOverdue.Should().Be(10);

        var page2 = await _client.GetFromJsonAsync<OverdueReportResponse>("/api/v1/admin/reports/overdue?page=2&pageSize=2");
        page2!.Items.Should().ContainSingle();
        page2.Items[0].InstallmentId.Should().Be(ov3.Id);

        // 2. Filter by cohortId, studentId, minDaysOverdue
        var byMinDays = await _client.GetFromJsonAsync<OverdueReportResponse>(
            "/api/v1/admin/reports/overdue?minDaysOverdue=10");
        byMinDays!.TotalCount.Should().Be(2);
        byMinDays.TotalOverdueAmount.Should().Be(1250.00m);

        var byStudent = await _client.GetFromJsonAsync<OverdueReportResponse>(
            $"/api/v1/admin/reports/overdue?studentId={s2.Id}");
        byStudent!.TotalCount.Should().Be(1);
        byStudent.TotalOverdueAmount.Should().Be(500.00m);

        var byCohort = await _client.GetFromJsonAsync<OverdueReportResponse>(
            $"/api/v1/admin/reports/overdue?cohortId={coh1.Id}");
        byCohort!.TotalCount.Should().Be(2);
        byCohort.TotalOverdueAmount.Should().Be(1050.00m);
    }
}

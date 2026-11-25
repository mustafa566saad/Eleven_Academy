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
public class AdminDashboardTests(CustomWebApplicationFactory factory)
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

    private static async Task ResetReportingStateAsync(ElevenDbContext db)
    {
        await db.PaymentAllocations.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Payments.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Installments.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.DiscountRedemptions.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Enrollments.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Cohorts.IgnoreQueryFilters()
            .Where(c => c.Status == CohortStatus.Open || c.Status == CohortStatus.InProgress)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, CohortStatus.Draft));
    }

    [Fact]
    public async Task GetDashboard_AuthChecksAndCleanBaseline_ReturnsExpectedStatusAndZeros()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        await ResetReportingStateAsync(db);

        _client.DefaultRequestHeaders.Authorization = null;
        (await _client.GetAsync("/api/v1/admin/dashboard")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        AuthorizeAs(Guid.NewGuid(), "st@e.a", Roles.Student);
        (await _client.GetAsync("/api/v1/admin/dashboard")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        AuthorizeAs(Guid.NewGuid(), "inst@e.a", Roles.Instructor);
        (await _client.GetAsync("/api/v1/admin/dashboard")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        AuthorizeAs(Guid.NewGuid(), "admin@e.a", Roles.Admin, Permissions.ReportsView);
        var response = await _client.GetAsync("/api/v1/admin/dashboard");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await response.Content.ReadFromJsonAsync<AdminDashboardResponse>();
        body.Should().NotBeNull();
        body!.ActiveStudentCount.Should().Be(0);
        body.ActiveEnrollmentCount.Should().Be(0);
        body.TotalRevenueCollected.Should().Be(0m);
        body.OutstandingBalance.Should().Be(0m);
        body.OverdueInstallmentCount.Should().Be(0);
        body.Currency.Should().Be("EGP");
        body.CohortFillRates.Should().BeEmpty();
    }

    [Fact]
    public async Task GetDashboard_WithSeededDataset_ReturnsExactMetricsAndLangAwareFillRates()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        await ResetReportingStateAsync(db);

        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);

        // Courses: one with EN+AR, one with AR only (verifies AR fallback when ?lang=en)
        var courseEnAr = await ReportsTestData.SeedCourseAsync(
            db, slug: $"dash_c1_{Guid.NewGuid():N}", titleEn: "Backend Bootcamp", titleAr: "معسكر الباك اند");
        var courseArOnly = await ReportsTestData.SeedCourseAsync(
            db, slug: $"dash_c2_{Guid.NewGuid():N}", titleEn: null, titleAr: "دورة قواعد البيانات");

        // Cohorts: Open (2/3 -> 66.67%), InProgress (1/4 -> 25.00%), Draft (excluded)
        var cohortOpen = await ReportsTestData.SeedCohortAsync(
            db, courseEnAr.Id, code: "COH-OPEN", status: CohortStatus.Open, capacity: 3, enrolledCount: 2);
        var cohortInProgress = await ReportsTestData.SeedCohortAsync(
            db, courseArOnly.Id, code: "COH-PROG", status: CohortStatus.InProgress, capacity: 4, enrolledCount: 1);
        var cohortDraft = await ReportsTestData.SeedCohortAsync(
            db, courseEnAr.Id, code: "COH-DRAFT", status: CohortStatus.Draft, capacity: 10, enrolledCount: 5);

        var plan1 = await ReportsTestData.SeedPricingPlanAsync(db, courseEnAr.Id, 1000m);
        var plan2 = await ReportsTestData.SeedPricingPlanAsync(db, courseArOnly.Id, 500m);

        var s1 = await ReportsTestData.SeedStudentAsync(db, $"s1_{Guid.NewGuid():N}@e.a");
        var s2 = await ReportsTestData.SeedStudentAsync(db, $"s2_{Guid.NewGuid():N}@e.a");

        // s1 has 2 Active enrollments (in Open and InProgress) + 1 Cancelled (in Draft)
        var e1 = await ReportsTestData.SeedEnrollmentAsync(db, s1.Id, cohortOpen.Id, plan1.Id, EnrollmentStatus.Active, now);
        var e2 = await ReportsTestData.SeedEnrollmentAsync(db, s1.Id, cohortInProgress.Id, plan2.Id, EnrollmentStatus.Active, now);
        var eCancelled = await ReportsTestData.SeedEnrollmentAsync(db, s1.Id, cohortDraft.Id, plan1.Id, EnrollmentStatus.Cancelled, now);

        // s2 has 1 Active enrollment (in Open)
        var e3 = await ReportsTestData.SeedEnrollmentAsync(db, s2.Id, cohortOpen.Id, plan1.Id, EnrollmentStatus.Active, now);

        // Payments: 2 Completed (600 + 250.50 = 850.50) + 1 Refunded (300, excluded)
        await ReportsTestData.SeedPaymentAsync(db, e1.Id, 600.00m, now.AddDays(-2), PaymentStatus.Completed);
        await ReportsTestData.SeedPaymentAsync(db, e2.Id, 250.50m, now.AddDays(-1), PaymentStatus.Completed);
        await ReportsTestData.SeedPaymentAsync(db, e3.Id, 300.00m, now.AddDays(-1), PaymentStatus.Refunded);

        // Installments:
        // e1: 600 Paid, 400 overdue (DueDate = today - 5, Paid = 100 -> remaining 300, overdue!)
        await ReportsTestData.SeedInstallmentAsync(db, e1.Id, 1, today.AddDays(-30), 600m, 600m, InstallmentStatus.Paid);
        await ReportsTestData.SeedInstallmentAsync(db, e1.Id, 2, today.AddDays(-5), 400m, 100m, InstallmentStatus.Pending);

        // e2: 250.50 Paid, 249.50 future (DueDate = today + 10, Paid = 0 -> remaining 249.50, not overdue)
        await ReportsTestData.SeedInstallmentAsync(db, e2.Id, 1, today.AddDays(-10), 250.50m, 250.50m, InstallmentStatus.Paid);
        await ReportsTestData.SeedInstallmentAsync(db, e2.Id, 2, today.AddDays(10), 249.50m, 0m, InstallmentStatus.Pending);

        // e3: 500 overdue (DueDate = today - 2, Paid = 0 -> remaining 500, overdue!), plus 500 Waived (excluded)
        await ReportsTestData.SeedInstallmentAsync(db, e3.Id, 1, today.AddDays(-2), 500m, 0m, InstallmentStatus.Overdue);
        await ReportsTestData.SeedInstallmentAsync(db, e3.Id, 2, today.AddDays(-1), 500m, 0m, InstallmentStatus.Waived);

        // Cancelled enrollment unpaid installment (excluded from outstanding & overdue)
        await ReportsTestData.SeedInstallmentAsync(db, eCancelled.Id, 1, today.AddDays(-10), 999m, 0m, InstallmentStatus.Pending);

        AuthorizeAs(Guid.NewGuid(), "admin@e.a", Roles.Admin, Permissions.ReportsView);
        var response = await _client.GetAsync("/api/v1/admin/dashboard?lang=en");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await response.Content.ReadFromJsonAsync<AdminDashboardResponse>();
        body.Should().NotBeNull();
        body!.ActiveStudentCount.Should().Be(2);
        body.ActiveEnrollmentCount.Should().Be(3);
        body.TotalRevenueCollected.Should().Be(850.50m);
        body.OutstandingBalance.Should().Be(1049.50m); // 300 + 249.50 + 500
        body.OverdueInstallmentCount.Should().Be(2);
        body.Currency.Should().Be("EGP");

        body.CohortFillRates.Should().HaveCount(2);
        body.CohortFillRates[0].Should().Be(new CohortFillRateDto(
            cohortOpen.Id, "COH-OPEN", "Backend Bootcamp", 2, 3, 66.67m));
        body.CohortFillRates[1].Should().Be(new CohortFillRateDto(
            cohortInProgress.Id, "COH-PROG", "دورة قواعد البيانات", 1, 4, 25.00m));
    }
}

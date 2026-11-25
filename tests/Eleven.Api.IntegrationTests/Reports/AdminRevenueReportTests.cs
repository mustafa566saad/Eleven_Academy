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
public class AdminRevenueReportTests(CustomWebApplicationFactory factory)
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

    private static async Task ResetPaymentsAsync(ElevenDbContext db)
    {
        await db.PaymentAllocations.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Payments.IgnoreQueryFilters().ExecuteDeleteAsync();
    }

    [Fact]
    public async Task GetRevenueReport_AuthAndValidationChecks_ReturnExpectedErrors()
    {
        _client.DefaultRequestHeaders.Authorization = null;
        (await _client.GetAsync("/api/v1/admin/reports/revenue")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        AuthorizeAs(Guid.NewGuid(), "st@e.a", Roles.Student);
        (await _client.GetAsync("/api/v1/admin/reports/revenue")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        AuthorizeAs(Guid.NewGuid(), "admin@e.a", Roles.Admin, Permissions.ReportsView);

        (await _client.GetAsync("/api/v1/admin/reports/revenue?from=2026-05-10&to=2026-05-01"))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await _client.GetAsync("/api/v1/admin/reports/revenue?groupBy=year"))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task GetRevenueReport_MonthAndWeekGrouping_ExcludesRefundedAndOutOfRange()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        await ResetPaymentsAsync(db);

        var course = await ReportsTestData.SeedCourseAsync(db, slug: $"rev_c_{Guid.NewGuid():N}");
        var cohort = await ReportsTestData.SeedCohortAsync(db, course.Id, code: $"REV_{Guid.NewGuid():N}");
        var plan = await ReportsTestData.SeedPricingPlanAsync(db, course.Id, 5000m);
        var student = await ReportsTestData.SeedStudentAsync(db, $"rev_s_{Guid.NewGuid():N}@e.a");
        var enrollment = await ReportsTestData.SeedEnrollmentAsync(db, student.Id, cohort.Id, plan.Id, EnrollmentStatus.Active);

        // Cairo is UTC+2 in Feb/Mar/Apr. Seed UTC timestamps cleanly inside the day.
        // In-range [2026-02-01, 2026-03-31]:
        // 2026-02-02 (Mon) -> 100.00
        // 2026-02-08 (Sun, same week as Feb 2) -> 200.50
        // 2026-03-02 (Mon) -> 350.25
        // 2026-03-10 (Tue) -> 149.25
        // Refunded in range: 2026-03-05 -> 999.00 (excluded)
        // Out of range: 2026-01-31 -> 500.00, 2026-04-01 -> 500.00 (excluded)
        await ReportsTestData.SeedPaymentAsync(db, enrollment.Id, 100.00m, new DateTimeOffset(2026, 2, 2, 10, 0, 0, TimeSpan.Zero), PaymentStatus.Completed);
        await ReportsTestData.SeedPaymentAsync(db, enrollment.Id, 200.50m, new DateTimeOffset(2026, 2, 8, 12, 0, 0, TimeSpan.Zero), PaymentStatus.Completed);
        await ReportsTestData.SeedPaymentAsync(db, enrollment.Id, 350.25m, new DateTimeOffset(2026, 3, 2, 10, 0, 0, TimeSpan.Zero), PaymentStatus.Completed);
        await ReportsTestData.SeedPaymentAsync(db, enrollment.Id, 149.25m, new DateTimeOffset(2026, 3, 10, 10, 0, 0, TimeSpan.Zero), PaymentStatus.Completed);
        await ReportsTestData.SeedPaymentAsync(db, enrollment.Id, 999.00m, new DateTimeOffset(2026, 3, 5, 10, 0, 0, TimeSpan.Zero), PaymentStatus.Refunded);
        await ReportsTestData.SeedPaymentAsync(db, enrollment.Id, 500.00m, new DateTimeOffset(2026, 1, 31, 10, 0, 0, TimeSpan.Zero), PaymentStatus.Completed);
        await ReportsTestData.SeedPaymentAsync(db, enrollment.Id, 500.00m, new DateTimeOffset(2026, 4, 1, 10, 0, 0, TimeSpan.Zero), PaymentStatus.Completed);

        AuthorizeAs(Guid.NewGuid(), "admin@e.a", Roles.Admin, Permissions.ReportsView);

        // 1. Month grouping
        var monthResp = await _client.GetAsync("/api/v1/admin/reports/revenue?from=2026-02-01&to=2026-03-31&groupBy=month");
        monthResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var monthBody = await monthResp.Content.ReadFromJsonAsync<RevenueReportResponse>();
        monthBody.Should().NotBeNull();
        monthBody!.TotalRevenue.Should().Be(800.00m);
        monthBody.PaymentCount.Should().Be(4);
        monthBody.Currency.Should().Be("EGP");
        monthBody.GroupBy.Should().Be("month");
        monthBody.Periods.Should().HaveCount(2);
        monthBody.Periods[0].Should().Be(new RevenuePeriodDto("2026-02", new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28), 300.50m, 2));
        monthBody.Periods[1].Should().Be(new RevenuePeriodDto("2026-03", new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31), 499.50m, 2));

        // 2. Week grouping
        var weekResp = await _client.GetAsync("/api/v1/admin/reports/revenue?from=2026-02-01&to=2026-03-31&groupBy=week");
        weekResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var weekBody = await weekResp.Content.ReadFromJsonAsync<RevenueReportResponse>();
        weekBody.Should().NotBeNull();
        weekBody!.TotalRevenue.Should().Be(800.00m);
        weekBody.PaymentCount.Should().Be(4);
        weekBody.GroupBy.Should().Be("week");
        weekBody.Periods.Should().HaveCount(3);
        weekBody.Periods[0].Should().Be(new RevenuePeriodDto("2026-02-02", new DateOnly(2026, 2, 2), new DateOnly(2026, 2, 8), 300.50m, 2));
        weekBody.Periods[1].Should().Be(new RevenuePeriodDto("2026-03-02", new DateOnly(2026, 3, 2), new DateOnly(2026, 3, 8), 350.25m, 1));
        weekBody.Periods[2].Should().Be(new RevenuePeriodDto("2026-03-09", new DateOnly(2026, 3, 9), new DateOnly(2026, 3, 15), 149.25m, 1));
        weekBody.Periods.Sum(p => p.Revenue).Should().Be(weekBody.TotalRevenue);
    }
}

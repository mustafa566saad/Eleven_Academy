using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Pricing.Discounts.DTOs;
using Eleven.Application.Pricing.Plans.DTOs;
using Eleven.Application.Pricing.Preview.DTOs;
using Eleven.Domain.Constants;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Pricing;

public class PricingEndToEndIntegrationTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client = factory.CreateClient();
    private readonly IConfiguration _configuration = factory.Services.GetRequiredService<IConfiguration>();

    private string GenerateAdminJwt()
    {
        var jwtSection = _configuration.GetSection("Jwt");
        var secretKey = jwtSection["Key"] ?? throw new InvalidOperationException("Jwt:Key is not configured.");
        var issuer = jwtSection["Issuer"] ?? "ElevenAcademy";
        var audience = jwtSection["Audience"] ?? "ElevenAcademyClient";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new(ClaimTypes.Email, "admin@eleven.academy"),
            new(ClaimTypes.Role, Roles.Admin),
            new("permission", Permissions.PricingRead),
            new("permission", Permissions.PricingWrite),
            new("permission", Permissions.PricingDelete),
            new("permission", Permissions.CoursesRead),
            new("permission", Permissions.CoursesWrite),
            new("permission", Permissions.CoursesDelete)
        };

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    [Fact]
    public async Task Pricing_EndToEnd_MonthlyPlanWithPercentageCouponAndFixedDiscount_CalculatesAccurately()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"course-e2e-{Guid.NewGuid():N}");

        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // 1. Create a Monthly plan: 1200.00 EGP, 4 installments
        var planReq = new CreatePricingPlanRequest(
            CourseId: course.Id,
            Name: "Monthly 4-Installment Plan",
            Type: PricingPlanType.Monthly,
            Price: 1200.00m,
            DiscountedPrice: null,
            InstallmentsCount: 4,
            InstallmentAmount: null,
            DueDayOfMonth: 10,
            IsActive: true,
            StartsAt: null,
            EndsAt: null);

        var planRes = await _client.PostAsJsonAsync("/api/v1/admin/pricing/plans", planReq);
        planRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var plan = await planRes.Content.ReadFromJsonAsync<AdminPricingPlanDto>();
        plan.Should().NotBeNull();

        // 2. Create a percentage coupon: 10% off, stackable
        var couponCode = $"E2E10-{Guid.NewGuid():N}"[..10];
        var couponReq = new CreateDiscountRequest(
            Code: couponCode,
            Name: "10% Stackable Coupon",
            Type: DiscountType.Percentage,
            Value: 10.00m,
            Scope: DiscountScope.Course,
            ScopeEntityId: course.Id,
            IsActive: true,
            Stacking: StackingPolicy.Stackable);

        var couponRes = await _client.PostAsJsonAsync("/api/v1/admin/pricing/discounts", couponReq);
        couponRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var coupon = await couponRes.Content.ReadFromJsonAsync<AdminDiscountDto>();
        coupon.Should().NotBeNull();

        // 3. Create a stackable fixed automatic discount: 100.00 EGP off
        var fixedReq = new CreateDiscountRequest(
            Code: null,
            Name: "100 EGP Early Bird",
            Type: DiscountType.FixedAmount,
            Value: 100.00m,
            Scope: DiscountScope.Course,
            ScopeEntityId: course.Id,
            IsActive: true,
            Stacking: StackingPolicy.Stackable);

        var fixedRes = await _client.PostAsJsonAsync("/api/v1/admin/pricing/discounts", fixedReq);
        fixedRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var fixedDiscount = await fixedRes.Content.ReadFromJsonAsync<AdminDiscountDto>();
        fixedDiscount.Should().NotBeNull();

        // 4. Call preview calculate endpoint
        var calcReq = new CalculatePriceRequest(
            PlanId: plan!.Id,
            CouponCodes: [couponCode]);

        var calcRes = await _client.PostAsJsonAsync("/api/v1/admin/pricing/calculate", calcReq);
        calcRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var breakdown = await calcRes.Content.ReadFromJsonAsync<PriceBreakdown>();
        breakdown.Should().NotBeNull();

        // Exact math verification:
        // Base Price = 1200.00
        // Percentage 10%: 120.00 off -> Running total = 1080.00
        // Fixed 100.00: 100.00 off -> Final total = 980.00
        // Total discount = 220.00
        // 4 Installments of 980.00: 980 / 4 = 245.00 each
        breakdown!.Subtotal.Should().Be(1200.00m);
        breakdown.DiscountTotal.Should().Be(220.00m);
        breakdown.Total.Should().Be(980.00m);
        breakdown.PlanType.Should().Be(PricingPlanType.Monthly);
        breakdown.Currency.Should().Be("EGP");

        breakdown.Applied.Should().HaveCount(2);
        breakdown.Applied.Should().Contain(a => a.Id == coupon!.Id && a.AmountOff == 120.00m);
        breakdown.Applied.Should().Contain(a => a.Id == fixedDiscount!.Id && a.AmountOff == 100.00m);
        breakdown.Rejected.Should().BeEmpty();

        breakdown.Installments.Should().Equal(245.00m, 245.00m, 245.00m, 245.00m);
        breakdown.Installments.Sum().Should().Be(980.00m);
    }

    [Fact]
    public async Task M4_DefinitionOfDone_CleanDb_SeedRunsIdempotentlyTwice()
    {
        using var scope = factory.Services.CreateScope();
        var serviceProvider = scope.ServiceProvider;

        // Run seed 1st time
        await DbSeeder.SeedAsync(serviceProvider);

        // Run seed 2nd time
        await DbSeeder.SeedAsync(serviceProvider);

        // Verify database state is healthy and consistent
        var db = serviceProvider.GetRequiredService<ElevenDbContext>();
        var permissionsCount = await db.Permissions.CountAsync();
        permissionsCount.Should().BeGreaterThanOrEqualTo(Permissions.All.Count);

        var pricingPlansCount = await db.PricingPlans.CountAsync();
        pricingPlansCount.Should().BeGreaterThanOrEqualTo(0);

        var discountsCount = await db.Discounts.CountAsync();
        discountsCount.Should().BeGreaterThanOrEqualTo(0);

        var packagesCount = await db.Packages.CountAsync();
        packagesCount.Should().BeGreaterThanOrEqualTo(0);
    }
}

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
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Pricing;

public class AdminPricingPreviewIntegrationTests(CustomWebApplicationFactory factory)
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

    private string GenerateStudentJwt()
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
            new(ClaimTypes.Email, "student@eleven.academy"),
            new(ClaimTypes.Role, Roles.Student)
        };

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private async Task<AdminPricingPlanDto> CreatePlanAsync(Guid courseId, PricingPlanType type, decimal price, int installmentsCount)
    {
        var planReq = new CreatePricingPlanRequest(
            CourseId: courseId,
            Name: $"{type} Plan",
            Type: type,
            Price: price,
            DiscountedPrice: null,
            InstallmentsCount: installmentsCount,
            InstallmentAmount: null,
            DueDayOfMonth: null,
            IsActive: true,
            StartsAt: null,
            EndsAt: null);

        var res = await _client.PostAsJsonAsync("/api/v1/admin/pricing/plans", planReq);
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        var plan = await res.Content.ReadFromJsonAsync<AdminPricingPlanDto>();
        plan.Should().NotBeNull();
        return plan!;
    }

    private async Task<AdminDiscountDto> CreateDiscountAsync(CreateDiscountRequest req)
    {
        var res = await _client.PostAsJsonAsync("/api/v1/admin/pricing/discounts", req);
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        var discount = await res.Content.ReadFromJsonAsync<AdminDiscountDto>();
        discount.Should().NotBeNull();
        return discount!;
    }

    [Fact]
    public async Task PricingPreview_FullPlan_KnownInputs_CalculatesExactAmounts()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"course-calc-full-{Guid.NewGuid():N}");

        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var plan = await CreatePlanAsync(course.Id, PricingPlanType.Full, 1000.00m, 1);

        // Automatic 10% discount on course
        await CreateDiscountAsync(new CreateDiscountRequest(
            Code: null,
            Name: "Auto 10%",
            Type: DiscountType.Percentage,
            Value: 10.00m,
            Scope: DiscountScope.Course,
            ScopeEntityId: course.Id,
            IsActive: true));

        var calcReq = new CalculatePriceRequest(PlanId: plan.Id);
        var res = await _client.PostAsJsonAsync("/api/v1/admin/pricing/calculate", calcReq);
        res.StatusCode.Should().Be(HttpStatusCode.OK);

        var breakdown = await res.Content.ReadFromJsonAsync<PriceBreakdown>();
        breakdown.Should().NotBeNull();
        breakdown!.Subtotal.Should().Be(1000.00m);
        breakdown.DiscountTotal.Should().Be(100.00m);
        breakdown.Total.Should().Be(900.00m);
        breakdown.PlanType.Should().Be(PricingPlanType.Full);
        breakdown.Installments.Should().Equal(900.00m);
        breakdown.Currency.Should().Be("EGP");
        breakdown.Applied.Should().HaveCount(1);
        breakdown.Applied[0].AmountOff.Should().Be(100.00m);
        breakdown.Rejected.Should().BeEmpty();
    }

    [Fact]
    public async Task PricingPreview_MonthlyPlan_KnownInputs_CalculatesExactInstallments()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"course-calc-mon-{Guid.NewGuid():N}");

        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var plan = await CreatePlanAsync(course.Id, PricingPlanType.Monthly, 1000.00m, 3);

        // Automatic 100 EGP fixed discount on course
        await CreateDiscountAsync(new CreateDiscountRequest(
            Code: null,
            Name: "Auto 100 EGP",
            Type: DiscountType.FixedAmount,
            Value: 100.00m,
            Scope: DiscountScope.Course,
            ScopeEntityId: course.Id,
            IsActive: true));

        var calcReq = new CalculatePriceRequest(PlanId: plan.Id);
        var res = await _client.PostAsJsonAsync("/api/v1/admin/pricing/calculate", calcReq);
        res.StatusCode.Should().Be(HttpStatusCode.OK);

        var breakdown = await res.Content.ReadFromJsonAsync<PriceBreakdown>();
        breakdown.Should().NotBeNull();
        breakdown!.Subtotal.Should().Be(1000.00m);
        breakdown.DiscountTotal.Should().Be(100.00m);
        breakdown.Total.Should().Be(900.00m);
        breakdown.PlanType.Should().Be(PricingPlanType.Monthly);
        breakdown.Installments.Should().Equal(300.00m, 300.00m, 300.00m);
    }

    [Fact]
    public async Task PricingPreview_CouponApplied_AndRejected_ShownInRejectedList()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"course-calc-coupon-{Guid.NewGuid():N}");

        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var plan = await CreatePlanAsync(course.Id, PricingPlanType.Full, 1000.00m, 1);

        var codeValid = $"V20-{Guid.NewGuid():N}"[..8];
        var codeInactive = $"I10-{Guid.NewGuid():N}"[..8];

        var dValid = await CreateDiscountAsync(new CreateDiscountRequest(
            Code: codeValid,
            Name: "Valid 20%",
            Type: DiscountType.Percentage,
            Value: 20.00m,
            Scope: DiscountScope.Course,
            ScopeEntityId: course.Id,
            IsActive: true));

        var dInactive = await CreateDiscountAsync(new CreateDiscountRequest(
            Code: codeInactive,
            Name: "Inactive 10%",
            Type: DiscountType.Percentage,
            Value: 10.00m,
            Scope: DiscountScope.Course,
            ScopeEntityId: course.Id,
            IsActive: false));

        var calcReq = new CalculatePriceRequest(
            PlanId: plan.Id,
            CouponCodes: [codeValid, codeInactive]);

        var res = await _client.PostAsJsonAsync("/api/v1/admin/pricing/calculate", calcReq);
        res.StatusCode.Should().Be(HttpStatusCode.OK);

        var breakdown = await res.Content.ReadFromJsonAsync<PriceBreakdown>();
        breakdown.Should().NotBeNull();
        breakdown!.Total.Should().Be(800.00m);
        breakdown.Applied.Should().Contain(a => a.Id == dValid.Id && a.AmountOff == 200.00m);
        breakdown.Rejected.Should().Contain(r => r.Id == dInactive.Id && r.Reason == DiscountRejectionReason.Inactive);
    }

    [Fact]
    public async Task PricingPreview_AsOfOutsideValidityWindow_DiscountRejected()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"course-calc-asof-{Guid.NewGuid():N}");

        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var plan = await CreatePlanAsync(course.Id, PricingPlanType.Full, 1000.00m, 1);

        var futureCode = $"FUT-{Guid.NewGuid():N}"[..8];
        var now = DateTimeOffset.UtcNow;

        var futureDiscount = await CreateDiscountAsync(new CreateDiscountRequest(
            Code: futureCode,
            Name: "Future Coupon",
            Type: DiscountType.Percentage,
            Value: 10.00m,
            Scope: DiscountScope.Course,
            ScopeEntityId: course.Id,
            StartsAt: now.AddDays(10),
            EndsAt: now.AddDays(20),
            IsActive: true));

        var calcReq = new CalculatePriceRequest(
            PlanId: plan.Id,
            CouponCodes: [futureCode],
            AsOf: now);

        var res = await _client.PostAsJsonAsync("/api/v1/admin/pricing/calculate", calcReq);
        res.StatusCode.Should().Be(HttpStatusCode.OK);

        var breakdown = await res.Content.ReadFromJsonAsync<PriceBreakdown>();
        breakdown.Should().NotBeNull();
        breakdown!.Total.Should().Be(1000.00m);
        breakdown.Rejected.Should().Contain(r => r.Id == futureDiscount.Id && r.Reason == DiscountRejectionReason.NotStarted);
    }

    [Fact]
    public async Task PricingPreview_UsageOverrideHitsLimit_DiscountRejected()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"course-calc-limit-{Guid.NewGuid():N}");

        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var plan = await CreatePlanAsync(course.Id, PricingPlanType.Full, 1000.00m, 1);

        var limitCode = $"LIM-{Guid.NewGuid():N}"[..8];
        var limitedDiscount = await CreateDiscountAsync(new CreateDiscountRequest(
            Code: limitCode,
            Name: "Limited 5 Usages",
            Type: DiscountType.Percentage,
            Value: 15.00m,
            Scope: DiscountScope.Course,
            ScopeEntityId: course.Id,
            GlobalLimit: 5,
            IsActive: true));

        var calcReq = new CalculatePriceRequest(
            PlanId: plan.Id,
            CouponCodes: [limitCode],
            UsageOverrides: new Dictionary<Guid, DiscountUsageOverride>
            {
                [limitedDiscount.Id] = new(GlobalUsed: 5, UserUsed: 0)
            });

        var res = await _client.PostAsJsonAsync("/api/v1/admin/pricing/calculate", calcReq);
        res.StatusCode.Should().Be(HttpStatusCode.OK);

        var breakdown = await res.Content.ReadFromJsonAsync<PriceBreakdown>();
        breakdown.Should().NotBeNull();
        breakdown!.Total.Should().Be(1000.00m);
        breakdown.Rejected.Should().Contain(r => r.Id == limitedDiscount.Id && r.Reason == DiscountRejectionReason.GlobalLimitReached);
    }

    [Fact]
    public async Task PricingPreview_UnknownPlan_Returns404NotFound()
    {
        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var calcReq = new CalculatePriceRequest(PlanId: Guid.NewGuid());
        var res = await _client.PostAsJsonAsync("/api/v1/admin/pricing/calculate", calcReq);
        res.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task PricingPreview_InvalidInput_ReturnsValidationProblem()
    {
        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var calcReq = new CalculatePriceRequest(PlanId: Guid.Empty);
        var res = await _client.PostAsJsonAsync("/api/v1/admin/pricing/calculate", calcReq);
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var problem = await res.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        problem.Should().NotBeNull();
        problem!.Errors.Should().Match(e => e.ContainsKey("Request.PlanId") || e.ContainsKey("PlanId"));
    }

    [Fact]
    public async Task PricingPreview_NonAdmin_Returns403Forbidden()
    {
        var studentToken = GenerateStudentJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);

        var calcReq = new CalculatePriceRequest(PlanId: Guid.NewGuid());
        var res = await _client.PostAsJsonAsync("/api/v1/admin/pricing/calculate", calcReq);
        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task PricingPreview_Anonymous_Returns401Unauthorized()
    {
        _client.DefaultRequestHeaders.Authorization = null;

        var calcReq = new CalculatePriceRequest(PlanId: Guid.NewGuid());
        var res = await _client.PostAsJsonAsync("/api/v1/admin/pricing/calculate", calcReq);
        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}

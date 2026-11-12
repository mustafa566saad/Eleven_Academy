using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Pricing.Discounts.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Pricing;

public class AdminDiscountsIntegrationTests(CustomWebApplicationFactory factory)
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
            new("permission", Permissions.PricingDelete)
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

    [Fact]
    public async Task Discount_AdminCRUD_Lifecycle_Succeeds()
    {
        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var rawCode = $"crud-{Guid.NewGuid():N}"[..12];
        var expectedUpperCode = rawCode.ToUpperInvariant();

        // 1. CREATE
        var createReq = new CreateDiscountRequest(
            Code: rawCode,
            Name: "Winter Launch Discount",
            Type: DiscountType.Percentage,
            Value: 20.00m,
            Scope: DiscountScope.All,
            ScopeEntityId: null,
            GlobalLimit: 100,
            PerUserLimit: 2,
            StartsAt: DateTimeOffset.UtcNow.AddDays(-1),
            EndsAt: DateTimeOffset.UtcNow.AddDays(30),
            IsActive: true,
            Stacking: StackingPolicy.Stackable);

        var createRes = await _client.PostAsJsonAsync("/api/v1/admin/pricing/discounts", createReq);
        createRes.StatusCode.Should().Be(HttpStatusCode.Created);

        var created = await createRes.Content.ReadFromJsonAsync<AdminDiscountDto>();
        created.Should().NotBeNull();
        created!.Id.Should().NotBeEmpty();
        created.Code.Should().Be(expectedUpperCode);
        created.Name.Should().Be("Winter Launch Discount");
        created.Type.Should().Be(DiscountType.Percentage);
        created.Value.Should().Be(20.00m);
        created.GlobalLimit.Should().Be(100);
        created.PerUserLimit.Should().Be(2);
        created.IsActive.Should().BeTrue();

        // 2. GET BY ID
        var getRes = await _client.GetAsync($"/api/v1/admin/pricing/discounts/{created.Id}");
        getRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var fetched = await getRes.Content.ReadFromJsonAsync<AdminDiscountDto>();
        fetched.Should().NotBeNull();
        fetched!.Id.Should().Be(created.Id);
        fetched.Code.Should().Be(expectedUpperCode);

        // 3. GET ALL (FILTERED)
        var listRes = await _client.GetAsync(
            $"/api/v1/admin/pricing/discounts?isActive=true&type=Percentage&code={expectedUpperCode[..4]}&pageSize=50");
        listRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var paged = await listRes.Content.ReadFromJsonAsync<PagedResult<AdminDiscountDto>>();
        paged.Should().NotBeNull();
        paged!.Items.Should().Contain(d => d.Id == created.Id);

        // 4. UPDATE
        var updatedCode = $"{rawCode}-up"[..12].ToUpperInvariant();
        var updateReq = new UpdateDiscountRequest(
            Code: updatedCode,
            Name: "Winter Launch Updated",
            Type: DiscountType.FixedAmount,
            Value: 500.00m,
            Scope: DiscountScope.All,
            ScopeEntityId: null,
            GlobalLimit: 50,
            PerUserLimit: 1,
            StartsAt: DateTimeOffset.UtcNow.AddDays(-2),
            EndsAt: DateTimeOffset.UtcNow.AddDays(15),
            IsActive: false,
            Stacking: StackingPolicy.Exclusive);

        var updateRes = await _client.PutAsJsonAsync($"/api/v1/admin/pricing/discounts/{created.Id}", updateReq);
        updateRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = await updateRes.Content.ReadFromJsonAsync<AdminDiscountDto>();
        updated.Should().NotBeNull();
        updated!.Code.Should().Be(updatedCode);
        updated.Name.Should().Be("Winter Launch Updated");
        updated.Type.Should().Be(DiscountType.FixedAmount);
        updated.Value.Should().Be(500.00m);
        updated.GlobalLimit.Should().Be(50);
        updated.PerUserLimit.Should().Be(1);
        updated.IsActive.Should().BeFalse();
        updated.Stacking.Should().Be(StackingPolicy.Exclusive);

        // 5. DELETE
        var deleteRes = await _client.DeleteAsync($"/api/v1/admin/pricing/discounts/{created.Id}");
        deleteRes.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // 6. GET AFTER DELETE -> 404
        var getDeletedRes = await _client.GetAsync($"/api/v1/admin/pricing/discounts/{created.Id}");
        getDeletedRes.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Discount_ValidationRules_ReturnedAsFieldErrors()
    {
        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // 1. Percentage value > 100 -> error for Value
        var percentOver100 = new CreateDiscountRequest(
            Code: "OVER100",
            Name: "Invalid 150%",
            Type: DiscountType.Percentage,
            Value: 150.00m);

        var res1 = await _client.PostAsJsonAsync("/api/v1/admin/pricing/discounts", percentOver100);
        res1.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var prob1 = await res1.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        prob1.Should().NotBeNull();
        prob1!.Errors.Should().ContainKey("Value");

        // 2. Value <= 0 -> error for Value
        var valZero = new CreateDiscountRequest(
            Code: "ZERO",
            Name: "Invalid Zero",
            Type: DiscountType.FixedAmount,
            Value: 0.00m);

        var res2 = await _client.PostAsJsonAsync("/api/v1/admin/pricing/discounts", valZero);
        res2.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var prob2 = await res2.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        prob2.Should().NotBeNull();
        prob2!.Errors.Should().ContainKey("Value");

        // 3. EndsAt <= StartsAt -> error for EndsAt
        var now = DateTimeOffset.UtcNow;
        var invertedDates = new CreateDiscountRequest(
            Code: "BADTIME",
            Name: "Inverted Dates",
            Type: DiscountType.Percentage,
            Value: 10.00m,
            StartsAt: now.AddDays(5),
            EndsAt: now.AddDays(2));

        var res3 = await _client.PostAsJsonAsync("/api/v1/admin/pricing/discounts", invertedDates);
        res3.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var prob3 = await res3.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        prob3.Should().NotBeNull();
        prob3!.Errors.Should().ContainKey("EndsAt");

        // 4. GlobalLimit < 1 -> error for GlobalLimit
        var badGlobal = new CreateDiscountRequest(
            Code: "BADGLOBAL",
            Name: "Bad Global",
            Type: DiscountType.Percentage,
            Value: 10.00m,
            GlobalLimit: 0);

        var res4 = await _client.PostAsJsonAsync("/api/v1/admin/pricing/discounts", badGlobal);
        res4.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var prob4 = await res4.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        prob4.Should().NotBeNull();
        prob4!.Errors.Should().ContainKey("GlobalLimit");

        // 5. PerUserLimit < 1 -> error for PerUserLimit
        var badUserLimit = new CreateDiscountRequest(
            Code: "BADUSER",
            Name: "Bad User",
            Type: DiscountType.Percentage,
            Value: 10.00m,
            PerUserLimit: 0);

        var res5 = await _client.PostAsJsonAsync("/api/v1/admin/pricing/discounts", badUserLimit);
        res5.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var prob5 = await res5.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        prob5.Should().NotBeNull();
        prob5!.Errors.Should().ContainKey("PerUserLimit");

        // 6. PerUserLimit > GlobalLimit -> error for PerUserLimit
        var userExceedsGlobal = new CreateDiscountRequest(
            Code: "LIMITMISMATCH",
            Name: "Limit Mismatch",
            Type: DiscountType.Percentage,
            Value: 10.00m,
            GlobalLimit: 5,
            PerUserLimit: 10);

        var res6 = await _client.PostAsJsonAsync("/api/v1/admin/pricing/discounts", userExceedsGlobal);
        res6.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var prob6 = await res6.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        prob6.Should().NotBeNull();
        prob6!.Errors.Should().ContainKey("PerUserLimit");
    }

    [Fact]
    public async Task Discount_DuplicateCode_Returns409Conflict()
    {
        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var code = $"DUP-{Guid.NewGuid():N}"[..12];

        var d1 = new CreateDiscountRequest(
            Code: code,
            Name: "First Discount",
            Type: DiscountType.Percentage,
            Value: 10.00m);

        var res1 = await _client.PostAsJsonAsync("/api/v1/admin/pricing/discounts", d1);
        res1.StatusCode.Should().Be(HttpStatusCode.Created);

        // Attempt second discount with same code (different casing)
        var d2 = new CreateDiscountRequest(
            Code: code.ToLowerInvariant(),
            Name: "Duplicate Discount",
            Type: DiscountType.FixedAmount,
            Value: 50.00m);

        var res2 = await _client.PostAsJsonAsync("/api/v1/admin/pricing/discounts", d2);
        res2.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var conflict = await res2.Content.ReadFromJsonAsync<ProblemDetails>();
        conflict.Should().NotBeNull();
        conflict!.Title.Should().Be("Discount.CodeConflict");
    }

    [Fact]
    public async Task Discount_CodeReuseAfterSoftDelete_Succeeds()
    {
        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var code = $"REUSE-{Guid.NewGuid():N}"[..12];

        // 1. Create first discount
        var d1 = new CreateDiscountRequest(
            Code: code,
            Name: "Initial Discount",
            Type: DiscountType.Percentage,
            Value: 15.00m);

        var res1 = await _client.PostAsJsonAsync("/api/v1/admin/pricing/discounts", d1);
        res1.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await res1.Content.ReadFromJsonAsync<AdminDiscountDto>();

        // 2. Delete it
        var delRes = await _client.DeleteAsync($"/api/v1/admin/pricing/discounts/{created!.Id}");
        delRes.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // 3. Recreate discount with the same code -> must succeed
        var d2 = new CreateDiscountRequest(
            Code: code.ToLowerInvariant(),
            Name: "Reused Code Discount",
            Type: DiscountType.FixedAmount,
            Value: 100.00m);

        var res2 = await _client.PostAsJsonAsync("/api/v1/admin/pricing/discounts", d2);
        res2.StatusCode.Should().Be(HttpStatusCode.Created);

        var recreated = await res2.Content.ReadFromJsonAsync<AdminDiscountDto>();
        recreated.Should().NotBeNull();
        recreated!.Code.Should().Be(code.ToUpperInvariant());
    }

    [Fact]
    public async Task AdminDiscounts_NonAdmin_Returns403Forbidden()
    {
        var studentToken = GenerateStudentJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);

        var dummyId = Guid.NewGuid();

        var getRes = await _client.GetAsync("/api/v1/admin/pricing/discounts");
        getRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var postRes = await _client.PostAsJsonAsync("/api/v1/admin/pricing/discounts", new CreateDiscountRequest(
            Code: "TEST", Name: "Test", Type: DiscountType.Percentage, Value: 10m));
        postRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var putRes = await _client.PutAsJsonAsync($"/api/v1/admin/pricing/discounts/{dummyId}", new UpdateDiscountRequest(
            Code: "TEST", Name: "Test", Type: DiscountType.Percentage, Value: 10m));
        putRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var delRes = await _client.DeleteAsync($"/api/v1/admin/pricing/discounts/{dummyId}");
        delRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AdminDiscounts_Anonymous_Returns401Unauthorized()
    {
        _client.DefaultRequestHeaders.Authorization = null;

        var dummyId = Guid.NewGuid();

        var getRes = await _client.GetAsync("/api/v1/admin/pricing/discounts");
        getRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var postRes = await _client.PostAsJsonAsync("/api/v1/admin/pricing/discounts", new CreateDiscountRequest(
            Code: "TEST", Name: "Test", Type: DiscountType.Percentage, Value: 10m));
        postRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var putRes = await _client.PutAsJsonAsync($"/api/v1/admin/pricing/discounts/{dummyId}", new UpdateDiscountRequest(
            Code: "TEST", Name: "Test", Type: DiscountType.Percentage, Value: 10m));
        putRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var delRes = await _client.DeleteAsync($"/api/v1/admin/pricing/discounts/{dummyId}");
        delRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}

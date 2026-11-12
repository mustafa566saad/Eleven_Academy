using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Pricing.Plans.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Pricing;

public class AdminPricingPlansIntegrationTests(CustomWebApplicationFactory factory)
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

    [Fact]
    public async Task PricingPlan_AdminCRUD_Lifecycle_Succeeds()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"course-crud-{Guid.NewGuid():N}");

        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // 1. CREATE
        var createReq = new CreatePricingPlanRequest(
            CourseId: course.Id,
            Name: "Full Tuition Plan",
            Type: PricingPlanType.Full,
            Price: 3500.00m,
            DiscountedPrice: 3000.00m,
            InstallmentsCount: 1,
            InstallmentAmount: null,
            DueDayOfMonth: null,
            IsActive: true,
            StartsAt: DateTimeOffset.UtcNow.AddDays(-1),
            EndsAt: DateTimeOffset.UtcNow.AddDays(30));

        var createRes = await _client.PostAsJsonAsync("/api/v1/admin/pricing/plans", createReq);
        createRes.StatusCode.Should().Be(HttpStatusCode.Created);

        var created = await createRes.Content.ReadFromJsonAsync<AdminPricingPlanDto>();
        created.Should().NotBeNull();
        created!.Id.Should().NotBeEmpty();
        created.Name.Should().Be("Full Tuition Plan");
        created.Price.Should().Be(3500.00m);
        created.DiscountedPrice.Should().Be(3000.00m);
        created.InstallmentsCount.Should().Be(1);

        // 2. GET BY ID
        var getRes = await _client.GetAsync($"/api/v1/admin/pricing/plans/{created.Id}");
        getRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var fetched = await getRes.Content.ReadFromJsonAsync<AdminPricingPlanDto>();
        fetched.Should().NotBeNull();
        fetched!.Id.Should().Be(created.Id);

        // 3. UPDATE
        var updateReq = new UpdatePricingPlanRequest(
            CourseId: course.Id,
            Name: "Updated Full Tuition Plan",
            Type: PricingPlanType.Full,
            Price: 4000.00m,
            DiscountedPrice: null,
            InstallmentsCount: 1,
            InstallmentAmount: null,
            DueDayOfMonth: null,
            IsActive: false,
            StartsAt: created.StartsAt,
            EndsAt: created.EndsAt);

        var updateRes = await _client.PutAsJsonAsync($"/api/v1/admin/pricing/plans/{created.Id}", updateReq);
        updateRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = await updateRes.Content.ReadFromJsonAsync<AdminPricingPlanDto>();
        updated.Should().NotBeNull();
        updated!.Name.Should().Be("Updated Full Tuition Plan");
        updated.Price.Should().Be(4000.00m);
        updated.IsActive.Should().BeFalse();

        // 4. DELETE
        var deleteRes = await _client.DeleteAsync($"/api/v1/admin/pricing/plans/{created.Id}");
        deleteRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // 5. GET AFTER DELETE -> 404
        var getDeletedRes = await _client.GetAsync($"/api/v1/admin/pricing/plans/{created.Id}");
        getDeletedRes.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task PricingPlan_FullVsMonthlyValidationErrors_ReturnedAsDictionary()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"course-val-{Guid.NewGuid():N}");

        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // Full plan with InstallmentsCount != 1 (e.g. 3) -> 400
        var invalidFullReq = new CreatePricingPlanRequest(
            CourseId: course.Id,
            Name: "Invalid Full",
            Type: PricingPlanType.Full,
            Price: 1000m,
            DiscountedPrice: null,
            InstallmentsCount: 3,
            InstallmentAmount: null,
            DueDayOfMonth: null,
            IsActive: true,
            StartsAt: null,
            EndsAt: null);

        var fullRes = await _client.PostAsJsonAsync("/api/v1/admin/pricing/plans", invalidFullReq);
        fullRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var fullProblem = await fullRes.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        fullProblem.Should().NotBeNull();
        fullProblem!.Errors.Should().ContainKey("InstallmentsCount");

        // Monthly plan with InstallmentsCount = 1 -> 400
        var invalidMonthlyLowReq = new CreatePricingPlanRequest(
            CourseId: course.Id,
            Name: "Invalid Monthly Low",
            Type: PricingPlanType.Monthly,
            Price: 1000m,
            DiscountedPrice: null,
            InstallmentsCount: 1,
            InstallmentAmount: null,
            DueDayOfMonth: 15,
            IsActive: true,
            StartsAt: null,
            EndsAt: null);

        var monthlyLowRes = await _client.PostAsJsonAsync("/api/v1/admin/pricing/plans", invalidMonthlyLowReq);
        monthlyLowRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var monthlyLowProblem = await monthlyLowRes.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        monthlyLowProblem.Should().NotBeNull();
        monthlyLowProblem!.Errors.Should().ContainKey("InstallmentsCount");

        // Monthly plan with InstallmentsCount = 40 -> 400
        var invalidMonthlyHighReq = new CreatePricingPlanRequest(
            CourseId: course.Id,
            Name: "Invalid Monthly High",
            Type: PricingPlanType.Monthly,
            Price: 1000m,
            DiscountedPrice: null,
            InstallmentsCount: 40,
            InstallmentAmount: null,
            DueDayOfMonth: 15,
            IsActive: true,
            StartsAt: null,
            EndsAt: null);

        var monthlyHighRes = await _client.PostAsJsonAsync("/api/v1/admin/pricing/plans", invalidMonthlyHighReq);
        monthlyHighRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var monthlyHighProblem = await monthlyHighRes.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        monthlyHighProblem.Should().NotBeNull();
        monthlyHighProblem!.Errors.Should().ContainKey("InstallmentsCount");
    }

    [Fact]
    public async Task PricingPlan_Filtering_ByTypeIsActiveAndCourseId_FiltersAccurately()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"course-filter-{Guid.NewGuid():N}");

        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // Plan 1: Full, IsActive = true
        var p1 = new CreatePricingPlanRequest(course.Id, "P1", PricingPlanType.Full, 1000m, null, 1, null, null, true, null, null);
        await _client.PostAsJsonAsync("/api/v1/admin/pricing/plans", p1);

        // Plan 2: Monthly, IsActive = true
        var p2 = new CreatePricingPlanRequest(course.Id, "P2", PricingPlanType.Monthly, 1200m, null, 3, 400m, 10, true, null, null);
        await _client.PostAsJsonAsync("/api/v1/admin/pricing/plans", p2);

        // Plan 3: Full, IsActive = false
        var p3 = new CreatePricingPlanRequest(course.Id, "P3", PricingPlanType.Full, 1500m, null, 1, null, null, false, null, null);
        await _client.PostAsJsonAsync("/api/v1/admin/pricing/plans", p3);

        // 1. Filter by courseId
        var resCourse = await _client.GetAsync($"/api/v1/admin/pricing/plans?courseId={course.Id}&pageSize=50");
        resCourse.StatusCode.Should().Be(HttpStatusCode.OK);
        var pagedCourse = await resCourse.Content.ReadFromJsonAsync<PagedResult<AdminPricingPlanDto>>();
        pagedCourse!.Items.Should().HaveCount(3);

        // 2. Filter by type=Full
        var resType = await _client.GetAsync($"/api/v1/admin/pricing/plans?courseId={course.Id}&type=Full&pageSize=50");
        resType.StatusCode.Should().Be(HttpStatusCode.OK);
        var pagedType = await resType.Content.ReadFromJsonAsync<PagedResult<AdminPricingPlanDto>>();
        pagedType!.Items.Should().HaveCount(2);
        pagedType.Items.Should().OnlyContain(x => x.Type == PricingPlanType.Full);

        // 3. Filter by isActive=true
        var resActive = await _client.GetAsync($"/api/v1/admin/pricing/plans?courseId={course.Id}&isActive=true&pageSize=50");
        resActive.StatusCode.Should().Be(HttpStatusCode.OK);
        var pagedActive = await resActive.Content.ReadFromJsonAsync<PagedResult<AdminPricingPlanDto>>();
        pagedActive!.Items.Should().HaveCount(2);
        pagedActive.Items.Should().OnlyContain(x => x.IsActive);

        // 4. Combined filter: type=Full & isActive=true
        var resBoth = await _client.GetAsync($"/api/v1/admin/pricing/plans?courseId={course.Id}&type=Full&isActive=true&pageSize=50");
        resBoth.StatusCode.Should().Be(HttpStatusCode.OK);
        var pagedBoth = await resBoth.Content.ReadFromJsonAsync<PagedResult<AdminPricingPlanDto>>();
        pagedBoth!.Items.Should().ContainSingle();
        pagedBoth.Items[0].Name.Should().Be("P1");
    }

    [Fact]
    public async Task CourseHasPricingPlansGuard_BlocksCourseDelete_ThenAllowsAfterPlanDelete()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"course-guard-{Guid.NewGuid():N}");

        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // Create plan on the course
        var createPlanReq = new CreatePricingPlanRequest(
            CourseId: course.Id,
            Name: "Guarded Plan",
            Type: PricingPlanType.Full,
            Price: 2000m,
            DiscountedPrice: null,
            InstallmentsCount: 1,
            InstallmentAmount: null,
            DueDayOfMonth: null,
            IsActive: true,
            StartsAt: null,
            EndsAt: null);

        var planRes = await _client.PostAsJsonAsync("/api/v1/admin/pricing/plans", createPlanReq);
        planRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var plan = await planRes.Content.ReadFromJsonAsync<AdminPricingPlanDto>();
        plan.Should().NotBeNull();

        // 1. Attempt to delete course -> blocked by CourseHasPricingPlansGuard (409 Conflict)
        var deleteCourseRes = await _client.DeleteAsync($"/api/v1/admin/courses/{course.Id}");
        deleteCourseRes.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var conflictProblem = await deleteCourseRes.Content.ReadFromJsonAsync<ProblemDetails>();
        conflictProblem.Should().NotBeNull();
        conflictProblem!.Title.Should().Be("Course.HasPricingPlans");

        // 2. Delete the pricing plan
        var deletePlanRes = await _client.DeleteAsync($"/api/v1/admin/pricing/plans/{plan!.Id}");
        deletePlanRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // 3. Now attempt to delete course -> succeeds
        var deleteCourseAgainRes = await _client.DeleteAsync($"/api/v1/admin/courses/{course.Id}");
        deleteCourseAgainRes.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task AdminPricingPlans_NonAdmin_Returns403Forbidden()
    {
        var studentToken = GenerateStudentJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);

        var response = await _client.GetAsync("/api/v1/admin/pricing/plans");
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AdminPricingPlans_Anonymous_Returns401Unauthorized()
    {
        _client.DefaultRequestHeaders.Authorization = null;

        var response = await _client.GetAsync("/api/v1/admin/pricing/plans");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}

using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Pricing.Packages.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Pricing;

public class AdminPackagesIntegrationTests(CustomWebApplicationFactory factory)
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
    public async Task Package_AdminCRUD_Lifecycle_Succeeds()
    {
        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var uniqueSlug = $"package-crud-{Guid.NewGuid():N}";

        // 1. CREATE
        var createReq = new CreatePackageRequest(
            Slug: uniqueSlug,
            Price: 5000.00m,
            IsActive: true,
            DisplayOrder: 1,
            Translations:
            [
                new PackageTranslationDto("ar", "باقة البرمجة الشاملة", "وصف الباقة بالعربية"),
                new PackageTranslationDto("en", "Full Stack Package", "Full stack description")
            ]);

        var createRes = await _client.PostAsJsonAsync("/api/v1/admin/pricing/packages", createReq);
        createRes.StatusCode.Should().Be(HttpStatusCode.Created);

        var created = await createRes.Content.ReadFromJsonAsync<AdminPackageDto>();
        created.Should().NotBeNull();
        created!.Id.Should().NotBeEmpty();
        created.Slug.Should().Be(uniqueSlug);
        created.Price.Should().Be(5000.00m);
        created.IsActive.Should().BeTrue();
        created.DisplayOrder.Should().Be(1);
        created.Translations.Should().HaveCount(2);

        // 2. GET BY ID
        var getRes = await _client.GetAsync($"/api/v1/admin/pricing/packages/{created.Id}");
        getRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var fetched = await getRes.Content.ReadFromJsonAsync<AdminPackageDto>();
        fetched.Should().NotBeNull();
        fetched!.Id.Should().Be(created.Id);
        fetched.Slug.Should().Be(uniqueSlug);

        // 3. GET ALL (FILTERED)
        var foundInList = false;
        var page = 1;
        while (!foundInList)
        {
            var listRes = await _client.GetAsync($"/api/v1/admin/pricing/packages?isActive=true&page={page}&pageSize=50");
            listRes.StatusCode.Should().Be(HttpStatusCode.OK);
            var paged = await listRes.Content.ReadFromJsonAsync<PagedResult<AdminPackageDto>>();
            paged.Should().NotBeNull();
            if (paged!.Items.Any(p => p.Id == created.Id))
            {
                foundInList = true;
                break;
            }

            if (page * paged.PageSize >= paged.TotalCount || paged.Items.Count == 0)
            {
                break;
            }

            page++;
        }

        foundInList.Should().BeTrue("the newly created active package should appear in the filtered admin packages list");

        // 4. UPDATE
        var updatedSlug = $"{uniqueSlug}-updated";
        var updateReq = new UpdatePackageRequest(
            Slug: updatedSlug,
            Price: 6500.00m,
            IsActive: false,
            DisplayOrder: 5,
            Translations:
            [
                new PackageTranslationDto("ar", "باقة محدثة", "وصف محدث"),
                new PackageTranslationDto("en", "Updated Package", "Updated description")
            ]);

        var updateRes = await _client.PutAsJsonAsync($"/api/v1/admin/pricing/packages/{created.Id}", updateReq);
        updateRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = await updateRes.Content.ReadFromJsonAsync<AdminPackageDto>();
        updated.Should().NotBeNull();
        updated!.Slug.Should().Be(updatedSlug);
        updated.Price.Should().Be(6500.00m);
        updated.IsActive.Should().BeFalse();
        updated.DisplayOrder.Should().Be(5);

        // 5. DELETE
        var deleteRes = await _client.DeleteAsync($"/api/v1/admin/pricing/packages/{created.Id}");
        deleteRes.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // 6. GET AFTER DELETE -> 404
        var getDeletedRes = await _client.GetAsync($"/api/v1/admin/pricing/packages/{created.Id}");
        getDeletedRes.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Package_ArabicAndEnglishFallback_PopulatesEnglishWhenOnlyArabicProvided()
    {
        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var uniqueSlug = $"package-fallback-{Guid.NewGuid():N}";

        var createReq = new CreatePackageRequest(
            Slug: uniqueSlug,
            Price: 3000.00m,
            IsActive: true,
            DisplayOrder: null,
            Translations:
            [
                new PackageTranslationDto("ar", "باقة التصميم", "وصف باقة التصميم")
            ]);

        var res = await _client.PostAsJsonAsync("/api/v1/admin/pricing/packages", createReq);
        res.StatusCode.Should().Be(HttpStatusCode.Created);

        var created = await res.Content.ReadFromJsonAsync<AdminPackageDto>();
        created.Should().NotBeNull();
        created!.Translations.Should().HaveCount(2);

        var ar = created.Translations.FirstOrDefault(t => t.LanguageCode == "ar");
        ar.Should().NotBeNull();
        ar!.Name.Should().Be("باقة التصميم");
        ar.Description.Should().Be("وصف باقة التصميم");

        var en = created.Translations.FirstOrDefault(t => t.LanguageCode == "en");
        en.Should().NotBeNull();
        en!.Name.Should().Be("باقة التصميم"); // Fallback to Arabic name
        en.Description.Should().Be("وصف باقة التصميم"); // Fallback to Arabic description
    }

    [Fact]
    public async Task Package_ValidationErrors_ReturnedAsDictionary()
    {
        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // 1. Missing Arabic translation
        var missingArReq = new CreatePackageRequest(
            Slug: $"valid-slug-{Guid.NewGuid():N}",
            Price: 1000m,
            IsActive: true,
            DisplayOrder: 1,
            Translations:
            [
                new PackageTranslationDto("en", "Only English", "Desc")
            ]);

        var missingArRes = await _client.PostAsJsonAsync("/api/v1/admin/pricing/packages", missingArReq);
        missingArRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var missingArProblem = await missingArRes.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        missingArProblem.Should().NotBeNull();
        missingArProblem!.Errors.Should().ContainKey("Translations");

        // 2. Negative price
        var negativePriceReq = new CreatePackageRequest(
            Slug: $"valid-slug-{Guid.NewGuid():N}",
            Price: -50.00m,
            IsActive: true,
            DisplayOrder: 1,
            Translations:
            [
                new PackageTranslationDto("ar", "اسم الباقة", "وصف")
            ]);

        var negPriceRes = await _client.PostAsJsonAsync("/api/v1/admin/pricing/packages", negativePriceReq);
        negPriceRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var negPriceProblem = await negPriceRes.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        negPriceProblem.Should().NotBeNull();
        negPriceProblem!.Errors.Should().ContainKey("Price");

        // 3. Invalid slug format (uppercase & spaces)
        var invalidSlugReq = new CreatePackageRequest(
            Slug: "INVALID SLUG!",
            Price: 100m,
            IsActive: true,
            DisplayOrder: 1,
            Translations:
            [
                new PackageTranslationDto("ar", "اسم الباقة", "وصف")
            ]);

        var invalidSlugRes = await _client.PostAsJsonAsync("/api/v1/admin/pricing/packages", invalidSlugReq);
        invalidSlugRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var invalidSlugProblem = await invalidSlugRes.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        invalidSlugProblem.Should().NotBeNull();
        invalidSlugProblem!.Errors.Should().ContainKey("Slug");
    }

    [Fact]
    public async Task AdminPackages_NonAdmin_Returns403Forbidden()
    {
        var studentToken = GenerateStudentJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);

        var getRes = await _client.GetAsync("/api/v1/admin/pricing/packages");
        getRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var postRes = await _client.PostAsJsonAsync("/api/v1/admin/pricing/packages", new CreatePackageRequest(
            Slug: "test", Price: 100m, IsActive: true, DisplayOrder: null, Translations: []));
        postRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var putRes = await _client.PutAsJsonAsync($"/api/v1/admin/pricing/packages/{Guid.NewGuid()}", new UpdatePackageRequest(
            Slug: "test", Price: 100m, IsActive: true, DisplayOrder: 1, Translations: []));
        putRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var delRes = await _client.DeleteAsync($"/api/v1/admin/pricing/packages/{Guid.NewGuid()}");
        delRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AdminPackages_Anonymous_Returns401Unauthorized()
    {
        _client.DefaultRequestHeaders.Authorization = null;

        var getRes = await _client.GetAsync("/api/v1/admin/pricing/packages");
        getRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var postRes = await _client.PostAsJsonAsync("/api/v1/admin/pricing/packages", new CreatePackageRequest(
            Slug: "test", Price: 100m, IsActive: true, DisplayOrder: null, Translations: []));
        postRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var putRes = await _client.PutAsJsonAsync($"/api/v1/admin/pricing/packages/{Guid.NewGuid()}", new UpdatePackageRequest(
            Slug: "test", Price: 100m, IsActive: true, DisplayOrder: 1, Translations: []));
        putRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var delRes = await _client.DeleteAsync($"/api/v1/admin/pricing/packages/{Guid.NewGuid()}");
        delRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}

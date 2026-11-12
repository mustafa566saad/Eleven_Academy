using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Pricing.Packages.DTOs;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Pricing;

public class AdminPackageCoursesIntegrationTests(CustomWebApplicationFactory factory)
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

    private async Task<AdminPackageDto> CreateTestPackageAsync()
    {
        var uniqueSlug = $"package-courses-{Guid.NewGuid():N}";
        var req = new CreatePackageRequest(
            Slug: uniqueSlug,
            Price: 3000.00m,
            IsActive: true,
            DisplayOrder: 1,
            Translations:
            [
                new PackageTranslationDto("ar", "باقة تجريبية", "وصف الباقة التجريبية"),
                new PackageTranslationDto("en", "Test Package", "Test package description")
            ]);

        var res = await _client.PostAsJsonAsync("/api/v1/admin/pricing/packages", req);
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        var pkg = await res.Content.ReadFromJsonAsync<AdminPackageDto>();
        pkg.Should().NotBeNull();
        return pkg!;
    }

    [Fact]
    public async Task PackageCourses_AssignAndGet_Succeeds()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var c1 = await CatalogTestData.SeedCourseAsync(db, slug: $"course-assign-1-{Guid.NewGuid():N}");
        var c2 = await CatalogTestData.SeedCourseAsync(db, slug: $"course-assign-2-{Guid.NewGuid():N}");

        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var package = await CreateTestPackageAsync();

        // 1. Assign [C1, C2]
        var putRes = await _client.PutAsJsonAsync(
            $"/api/v1/admin/pricing/packages/{package.Id}/courses",
            new[] { c1.Id, c2.Id });

        putRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var assigned = await putRes.Content.ReadFromJsonAsync<IReadOnlyList<PackageCourseDto>>();
        assigned.Should().NotBeNull();
        assigned!.Should().HaveCount(2);
        assigned![0].CourseId.Should().Be(c1.Id);
        assigned[0].DisplayOrder.Should().Be(1);
        assigned[1].CourseId.Should().Be(c2.Id);
        assigned[1].DisplayOrder.Should().Be(2);

        // 2. GET current set
        var getRes = await _client.GetAsync($"/api/v1/admin/pricing/packages/{package.Id}/courses");
        getRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var current = await getRes.Content.ReadFromJsonAsync<IReadOnlyList<PackageCourseDto>>();
        current.Should().NotBeNull();
        current!.Should().HaveCount(2);
        current![0].CourseId.Should().Be(c1.Id);
        current[1].CourseId.Should().Be(c2.Id);
    }

    [Fact]
    public async Task PackageCourses_ReplaceSet_Succeeds()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var c1 = await CatalogTestData.SeedCourseAsync(db, slug: $"course-replace-1-{Guid.NewGuid():N}");
        var c2 = await CatalogTestData.SeedCourseAsync(db, slug: $"course-replace-2-{Guid.NewGuid():N}");
        var c3 = await CatalogTestData.SeedCourseAsync(db, slug: $"course-replace-3-{Guid.NewGuid():N}");

        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var package = await CreateTestPackageAsync();

        // Initially assign C1, C2
        await _client.PutAsJsonAsync(
            $"/api/v1/admin/pricing/packages/{package.Id}/courses",
            new[] { c1.Id, c2.Id });

        // Replace with only C3
        var replaceRes = await _client.PutAsJsonAsync(
            $"/api/v1/admin/pricing/packages/{package.Id}/courses",
            new[] { c3.Id });

        replaceRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var replaced = await replaceRes.Content.ReadFromJsonAsync<IReadOnlyList<PackageCourseDto>>();
        replaced.Should().NotBeNull();
        replaced!.Should().HaveCount(1);
        replaced![0].CourseId.Should().Be(c3.Id);
        replaced[0].DisplayOrder.Should().Be(1);

        // Confirm with GET
        var getRes = await _client.GetAsync($"/api/v1/admin/pricing/packages/{package.Id}/courses");
        getRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var current = await getRes.Content.ReadFromJsonAsync<IReadOnlyList<PackageCourseDto>>();
        current.Should().NotBeNull();
        current!.Should().HaveCount(1);
        current![0].CourseId.Should().Be(c3.Id);
    }

    [Fact]
    public async Task PackageCourses_DuplicateCourseId_ReturnsBadRequest()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var c1 = await CatalogTestData.SeedCourseAsync(db, slug: $"course-dup-{Guid.NewGuid():N}");

        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var package = await CreateTestPackageAsync();

        var putRes = await _client.PutAsJsonAsync(
            $"/api/v1/admin/pricing/packages/{package.Id}/courses",
            new[] { c1.Id, c1.Id });

        putRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task PackageCourses_UnknownCourseId_ReturnsBadRequest()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var c1 = await CatalogTestData.SeedCourseAsync(db, slug: $"course-unknown-{Guid.NewGuid():N}");

        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var package = await CreateTestPackageAsync();

        var putRes = await _client.PutAsJsonAsync(
            $"/api/v1/admin/pricing/packages/{package.Id}/courses",
            new[] { c1.Id, Guid.NewGuid() });

        putRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task CourseInPackageGuard_BlocksCourseDeletion_ThenAllowsAfterPackageRemoval()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var c1 = await CatalogTestData.SeedCourseAsync(db, slug: $"course-guard-1-{Guid.NewGuid():N}");
        var c2 = await CatalogTestData.SeedCourseAsync(db, slug: $"course-guard-2-{Guid.NewGuid():N}");

        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var package = await CreateTestPackageAsync();

        // Assign C1 and C2 to active package
        var assignRes = await _client.PutAsJsonAsync(
            $"/api/v1/admin/pricing/packages/{package.Id}/courses",
            new[] { c1.Id, c2.Id });
        assignRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // 1. Attempt to delete C1 -> blocked by CourseInPackageGuard (409 Conflict)
        var deleteC1Res = await _client.DeleteAsync($"/api/v1/admin/courses/{c1.Id}");
        deleteC1Res.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var conflictProblem = await deleteC1Res.Content.ReadFromJsonAsync<ProblemDetails>();
        conflictProblem.Should().NotBeNull();
        conflictProblem!.Title.Should().Be("Course.InPackage");

        // 2. Remove C1 by replacing courses with only [C2]
        var replaceRes = await _client.PutAsJsonAsync(
            $"/api/v1/admin/pricing/packages/{package.Id}/courses",
            new[] { c2.Id });
        replaceRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // 3. Now attempt to delete C1 -> succeeds (204 NoContent)
        var deleteAgainRes = await _client.DeleteAsync($"/api/v1/admin/courses/{c1.Id}");
        deleteAgainRes.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task AdminPackageCourses_NonAdmin_Returns403Forbidden()
    {
        var studentToken = GenerateStudentJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);

        var dummyId = Guid.NewGuid();

        var getRes = await _client.GetAsync($"/api/v1/admin/pricing/packages/{dummyId}/courses");
        getRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var putRes = await _client.PutAsJsonAsync(
            $"/api/v1/admin/pricing/packages/{dummyId}/courses",
            new[] { Guid.NewGuid() });
        putRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AdminPackageCourses_Anonymous_Returns401Unauthorized()
    {
        _client.DefaultRequestHeaders.Authorization = null;

        var dummyId = Guid.NewGuid();

        var getRes = await _client.GetAsync($"/api/v1/admin/pricing/packages/{dummyId}/courses");
        getRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var putRes = await _client.PutAsJsonAsync(
            $"/api/v1/admin/pricing/packages/{dummyId}/courses",
            new[] { Guid.NewGuid() });
        putRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task PackageCourses_UnknownPackageId_ReturnsNotFound()
    {
        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var dummyId = Guid.NewGuid();

        var getRes = await _client.GetAsync($"/api/v1/admin/pricing/packages/{dummyId}/courses");
        getRes.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var putRes = await _client.PutAsJsonAsync(
            $"/api/v1/admin/pricing/packages/{dummyId}/courses",
            new[] { Guid.NewGuid() });
        putRes.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}

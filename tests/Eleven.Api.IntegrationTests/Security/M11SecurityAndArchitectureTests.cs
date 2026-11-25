using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Eleven.Api.Controllers;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Evaluations.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Infrastructure.Authorization;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Security;

[Collection("IntegrationTests")]
public class M11SecurityAndArchitectureTests(CustomWebApplicationFactory factory)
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

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Eleven.slnx")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not locate repository root containing Eleven.slnx.");
    }

    [Fact]
    public void A01_AllProtectedControllersAndActions_HaveAuthorizeAndPermissionAttributes()
    {
        var apiAssembly = typeof(BaseApiController).Assembly;
        var controllers = apiAssembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && typeof(ControllerBase).IsAssignableFrom(t))
            .ToList();

        var violations = new List<string>();

        foreach (var controller in controllers)
        {
            var routeTemplates = controller
                .GetCustomAttributes<RouteAttribute>(inherit: true)
                .Select(r => r.Template.Replace("v{version:apiVersion}", "v1", StringComparison.OrdinalIgnoreCase).TrimStart('/'))
                .ToList();

            var isAdminOrInstructor = routeTemplates.Any(r =>
                MatchesRouteSegmentPrefix(r, "api/v1/admin") ||
                MatchesRouteSegmentPrefix(r, "api/v1/instructor"));

            var isMe = routeTemplates.Any(r =>
                MatchesRouteSegmentPrefix(r, "api/v1/me"));

            var hasClassAuthorize = controller.GetCustomAttributes<AuthorizeAttribute>(inherit: true).Any();
            var hasClassPermission = controller.GetCustomAttributes<HasPermissionAttribute>(inherit: true).Any();

            if (isAdminOrInstructor)
            {
                if (!hasClassAuthorize)
                {
                    violations.Add($"{controller.Name}: missing class-level [Authorize]");
                }

                var actions = controller
                    .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                    .Where(m => m.GetCustomAttributes<HttpMethodAttribute>(inherit: true).Any());

                foreach (var action in actions)
                {
                    var hasAllowAnonymous = action.GetCustomAttributes<AllowAnonymousAttribute>(inherit: true).Any();
                    if (hasAllowAnonymous)
                    {
                        violations.Add($"{controller.Name}.{action.Name}: [AllowAnonymous] is not permitted on admin/instructor routes");
                        continue;
                    }

                    var hasActionPermission = action.GetCustomAttributes<HasPermissionAttribute>(inherit: true).Any();
                    if (!hasClassPermission && !hasActionPermission)
                    {
                        violations.Add($"{controller.Name}.{action.Name}: missing [HasPermission]");
                    }
                }
            }

            if (isMe && !hasClassAuthorize)
            {
                violations.Add($"{controller.Name}: missing class-level [Authorize] on /api/v1/me route");
            }
        }

        violations.Should().BeEmpty("all admin/instructor/me routes must enforce authentication and permissions");
    }

    private static bool MatchesRouteSegmentPrefix(string route, string prefix) =>
        route.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
        route.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase);

    [Fact]
    public void SoftDeleteFilterIntegrity_AllISoftDeletableEntities_HaveGlobalQueryFilter()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var softDeletableEntities = db.Model.GetEntityTypes()
            .Where(et => typeof(ISoftDeletable).IsAssignableFrom(et.ClrType))
            .ToList();

        softDeletableEntities.Should().NotBeEmpty();

        var missingFilters = softDeletableEntities
            .Where(et => !et.GetDeclaredQueryFilters().Any())
            .Select(et => et.ClrType.Name)
            .ToList();

        missingFilters.Should().BeEmpty("every ISoftDeletable entity must have an EF Core global query filter");
    }

    [Fact]
    public void A03_SqlInjectionGuard_NoInterpolatedOrConcatenatedRawSqlInSrc()
    {
        var srcDir = Path.Combine(FindRepoRoot(), "src");
        var csFiles = Directory.GetFiles(srcDir, "*.cs", SearchOption.AllDirectories);

        var unsafePattern = new Regex(
            @"(FromSqlRaw|ExecuteSqlRaw|ExecuteSqlRawAsync)\s*\(\s*(\$""|""[^""]*""\s*\+)",
            RegexOptions.Compiled);

        var hits = new List<string>();
        foreach (var file in csFiles)
        {
            var content = File.ReadAllText(file);
            if (unsafePattern.IsMatch(content))
            {
                hits.Add(Path.GetRelativePath(srcDir, file));
            }
        }

        hits.Should().BeEmpty("raw SQL must never be constructed via string interpolation or concatenation");
    }

    [Fact]
    public void A02_A07_NoHardcodedSecrets_InAppSettingsAndDockerCompose()
    {
        var root = FindRepoRoot();

        // 1. Check src/Eleven.Api/appsettings.json
        var appSettingsPath = Path.Combine(root, "src", "Eleven.Api", "appsettings.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(appSettingsPath));

        if (doc.RootElement.TryGetProperty("Jwt", out var jwt) &&
            jwt.TryGetProperty("Key", out var jwtKey))
        {
            jwtKey.GetString().Should().BeNullOrWhiteSpace("Jwt:Key must not be hardcoded in appsettings.json");
        }

        if (doc.RootElement.TryGetProperty("SuperAdmin", out var superAdmin) &&
            superAdmin.TryGetProperty("Password", out var superAdminPassword))
        {
            superAdminPassword.GetString().Should().BeNullOrWhiteSpace("SuperAdmin:Password must not be hardcoded in appsettings.json");
        }

        // 2. Check docker-compose.yml for literal SA_PASSWORD or Jwt__Key
        var composePath = Path.Combine(root, "docker-compose.yml");
        if (File.Exists(composePath))
        {
            var lines = File.ReadAllLines(composePath);
            foreach (var rawLine in lines)
            {
                var line = rawLine.Trim();
                if (line.StartsWith('#'))
                {
                    continue;
                }

                if (line.Contains("SA_PASSWORD", StringComparison.OrdinalIgnoreCase) && line.Contains('='))
                {
                    var val = line[(line.IndexOf('=') + 1)..].Trim();
                    val.Should().Contain("${SA_PASSWORD}", "SA_PASSWORD in docker-compose.yml must use env var substitution");
                }

                if (line.Contains("Jwt__Key", StringComparison.OrdinalIgnoreCase) && line.Contains('='))
                {
                    var val = line[(line.IndexOf('=') + 1)..].Trim();
                    val.Should().Contain("${", "Jwt__Key in docker-compose.yml must use env var substitution");
                }
            }
        }
    }

    [Fact]
    public async Task SecurityHeadersAndProblemDetails_PresentWithoutStackTraces()
    {
        // 1. Unauthenticated request still carries baseline security headers
        _client.DefaultRequestHeaders.Authorization = null;
        var unauthResp = await _client.GetAsync("/api/v1/admin/dashboard");
        unauthResp.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        unauthResp.Headers.TryGetValues("X-Content-Type-Options", out var nosniff).Should().BeTrue();
        nosniff.Should().Contain("nosniff");
        unauthResp.Headers.TryGetValues("X-Frame-Options", out var frameOptions).Should().BeTrue();
        frameOptions.Should().NotBeEmpty();

        // 2. 404 ProblemDetails response contains RFC 7807 fields and no stack trace
        AuthorizeAs(Guid.NewGuid(), "sec_admin@e.a", Roles.Admin, Permissions.AnnouncementsRead);
        var notFoundResp = await _client.GetAsync($"/api/v1/admin/announcements/{Guid.NewGuid()}");
        notFoundResp.StatusCode.Should().Be(HttpStatusCode.NotFound);
        notFoundResp.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");

        var rawBody = await notFoundResp.Content.ReadAsStringAsync();
        rawBody.Should().NotContain("at Eleven.");
        rawBody.Should().NotContain("StackTrace");

        var problem = JsonSerializer.Deserialize<ProblemDetails>(rawBody, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        problem.Should().NotBeNull();
        problem!.Status.Should().Be(404);
        problem.Title.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task IdorSpotCheck_StudentBCannotAccessStudentAResources()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var course = await ReportsTestData.SeedCourseAsync(db, $"idor_c_{Guid.NewGuid():N}");
        var cohort = await ReportsTestData.SeedCohortAsync(db, course.Id, $"IDOR-{Guid.NewGuid():N}"[..16], CohortStatus.Open);
        var plan = await ReportsTestData.SeedPricingPlanAsync(db, course.Id, 1000m);

        var studentA = await ReportsTestData.SeedStudentAsync(db, $"idor_a_{Guid.NewGuid():N}@e.a");
        var studentB = await ReportsTestData.SeedStudentAsync(db, $"idor_b_{Guid.NewGuid():N}@e.a");

        var enrollmentA = await ReportsTestData.SeedEnrollmentAsync(db, studentA.Id, cohort.Id, plan.Id, EnrollmentStatus.Active);
        await ReportsTestData.SeedInstallmentAsync(db, enrollmentA.Id, 1, DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10)), 1000m);
        var notificationA = await NotificationTestData.SeedNotificationAsync(db, studentA.Id, title: "Private A");

        var rubric = new EvaluationRubric
        {
            Id = Guid.NewGuid(),
            CourseId = course.Id,
            Name = "IDOR Rubric",
            IsActive = true
        };
        db.EvaluationRubrics.Add(rubric);
        var evaluationA = new Evaluation
        {
            Id = Guid.NewGuid(),
            CohortId = cohort.Id,
            StudentId = studentA.Id,
            RubricId = rubric.Id,
            EvaluatorUserId = Guid.NewGuid().ToString(),
            EvaluationDate = DateOnly.FromDateTime(DateTime.UtcNow),
            IsVisible = true,
            PublishedAt = DateTimeOffset.UtcNow
        };
        db.Evaluations.Add(evaluationA);
        await db.SaveChangesAsync();

        AuthorizeAs(studentB.Id, studentB.Email!, Roles.Student);

        // 1. Notification IDOR -> 404
        var notifResp = await _client.PatchAsync($"/api/v1/me/notifications/{notificationA.Id}/read", null);
        notifResp.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // 2. Enrollment installments IDOR -> 404 or 403
        var instResp = await _client.GetAsync($"/api/v1/me/enrollments/{enrollmentA.Id}/installments");
        instResp.StatusCode.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.Forbidden);

        // 3. Evaluation IDOR -> 404 or 403, and list /me/evaluations must not contain Student A's evaluation
        var evalDetailResp = await _client.GetAsync($"/api/v1/me/evaluations/{evaluationA.Id}");
        evalDetailResp.StatusCode.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.Forbidden);

        var evalListResp = await _client.GetFromJsonAsync<PagedResult<StudentEvaluationListItemDto>>("/api/v1/me/evaluations");
        evalListResp!.Items.Should().NotContain(e => e.Id == evaluationA.Id);
    }
}

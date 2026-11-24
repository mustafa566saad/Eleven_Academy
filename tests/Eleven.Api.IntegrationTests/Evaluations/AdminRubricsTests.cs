using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Evaluations.DTOs;
using Eleven.Domain.Constants;
using Eleven.Domain.Evaluations;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Evaluations;

[Collection("IntegrationTests")]
public class AdminRubricsTests(CustomWebApplicationFactory factory)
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

    [Fact]
    public async Task RubricsCrud_ListFilterGetUpdateDeleteAndGuards()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var (course, cohort, instructorUser, _, plan) =
            await EvaluationTestData.SeedCourseCohortInstructorAsync(db);
        var (student, _) = await EvaluationTestData.SeedEnrolledStudentAsync(db, cohort.Id, plan.Id);

        AuthorizeAs(
            Guid.NewGuid(),
            "admin@eleven.academy",
            Roles.Admin,
            Permissions.RubricsManage,
            Permissions.CoursesDelete);

        // 1. Create two rubrics (one active, one inactive)
        var create1 = await _client.PostAsJsonAsync(
            $"/api/v1/admin/courses/{course.Id}/rubrics",
            new CreateRubricRequest("  Rubric Alpha  ", "First rubric", true));
        create1.StatusCode.Should().Be(HttpStatusCode.Created);
        var r1 = await create1.Content.ReadFromJsonAsync<RubricResponse>();
        r1!.Name.Should().Be("Rubric Alpha");
        r1.IsActive.Should().BeTrue();
        create1.Headers.Location!.ToString().Should().EndWith($"/api/v1/admin/rubrics/{r1.Id}");

        var create2 = await _client.PostAsJsonAsync(
            $"/api/v1/admin/courses/{course.Id}/rubrics",
            new CreateRubricRequest("Rubric Beta", null, false));
        create2.StatusCode.Should().Be(HttpStatusCode.Created);
        var r2 = await create2.Content.ReadFromJsonAsync<RubricResponse>();
        r2!.IsActive.Should().BeFalse();

        // 2. List all & list filtered by isActive
        var all = await _client.GetFromJsonAsync<List<RubricResponse>>(
            $"/api/v1/admin/courses/{course.Id}/rubrics");
        all!.Select(r => r.Id).Should().ContainInOrder(r2.Id, r1.Id);

        var activeOnly = await _client.GetFromJsonAsync<List<RubricResponse>>(
            $"/api/v1/admin/courses/{course.Id}/rubrics?isActive=true");
        activeOnly!.Select(r => r.Id).Should().Equal(r1.Id);

        // 3. Seed 2 criteria under r1 -> GetById returns criteriaCount = 2
        var c1 = await EvaluationTestData.SeedCriterionAsync(db, r1.Id, 10m, displayOrder: 1);
        var c2 = await EvaluationTestData.SeedCriterionAsync(db, r1.Id, 20m, displayOrder: 2);

        var detail = await _client.GetFromJsonAsync<RubricResponse>($"/api/v1/admin/rubrics/{r1.Id}");
        detail!.CriteriaCount.Should().Be(2);

        // 4. Update r2 (toggle IsActive)
        var updateRes = await _client.PutAsJsonAsync(
            $"/api/v1/admin/rubrics/{r2.Id}",
            new UpdateRubricRequest("Rubric Beta Updated", "Updated desc", true));
        updateRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var r2Updated = await updateRes.Content.ReadFromJsonAsync<RubricResponse>();
        r2Updated!.Name.Should().Be("Rubric Beta Updated");
        r2Updated.IsActive.Should().BeTrue();

        // 5. Deleting a course with rubrics (and no cohorts) -> 409 Course.HasRubrics
        var rubricOnlyCourse = await CatalogTestData.SeedCourseAsync(
            db,
            slug: $"rub_only_{Guid.NewGuid():N}",
            isPublished: false);
        await EvaluationTestData.SeedRubricAsync(db, rubricOnlyCourse.Id);
        var deleteCourseRes = await _client.DeleteAsync($"/api/v1/admin/courses/{rubricOnlyCourse.Id}");
        deleteCourseRes.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await deleteCourseRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title
            .Should().Be(EvaluationErrors.CourseHasRubrics);

        // 6. Soft-delete unused rubric r2 -> 204, then GetById -> 404
        var deleteR2Res = await _client.DeleteAsync($"/api/v1/admin/rubrics/{r2.Id}");
        deleteR2Res.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await _client.GetAsync($"/api/v1/admin/rubrics/{r2.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // 7. Seed an evaluation referencing r1 -> deleting r1 returns 409 Rubric.HasEvaluations
        await EvaluationTestData.SeedEvaluationAsync(
            db,
            cohort.Id,
            student.Id,
            r1.Id,
            instructorUser.Id.ToString(),
            new DateOnly(2026, 6, 5),
            [(c1.Id, 8m, null), (c2.Id, 18m, null)]);

        var deleteR1Res = await _client.DeleteAsync($"/api/v1/admin/rubrics/{r1.Id}");
        deleteR1Res.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await deleteR1Res.Content.ReadFromJsonAsync<ProblemDetails>())!.Title
            .Should().Be(EvaluationErrors.RubricHasEvaluations);
    }

    [Fact]
    public async Task Rubrics_AuthValidationAndNotFoundChecks()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"rub_auth_{Guid.NewGuid():N}", isPublished: false);

        // 1. Anonymous -> 401
        _client.DefaultRequestHeaders.Authorization = null;
        (await _client.GetAsync($"/api/v1/admin/courses/{course.Id}/rubrics"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // 2. Student -> 403
        AuthorizeAs(Guid.NewGuid(), "st@e.a", Roles.Student);
        (await _client.GetAsync($"/api/v1/admin/courses/{course.Id}/rubrics"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 3. Instructor (evaluations.manage only) -> 403
        AuthorizeAs(Guid.NewGuid(), "inst@e.a", Roles.Instructor, Permissions.EvaluationsManage);
        (await _client.PostAsJsonAsync(
            $"/api/v1/admin/courses/{course.Id}/rubrics",
            new CreateRubricRequest("Test")))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 4. Unknown courseId / rubricId -> 404; invalid body -> 400
        AuthorizeAs(Guid.NewGuid(), "admin@e.a", Roles.Admin, Permissions.RubricsManage);
        (await _client.GetAsync($"/api/v1/admin/courses/{Guid.NewGuid()}/rubrics"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await _client.GetAsync($"/api/v1/admin/rubrics/{Guid.NewGuid()}"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await _client.PostAsJsonAsync(
            $"/api/v1/admin/courses/{course.Id}/rubrics",
            new CreateRubricRequest("")))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}

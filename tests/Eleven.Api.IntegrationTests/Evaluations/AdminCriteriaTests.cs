using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Evaluations.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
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
public class AdminCriteriaTests(CustomWebApplicationFactory factory)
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
    public async Task Criteria_CrudTranslationsFallbackReorderAndScoreLocking()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var (course, cohort, instructorUser, _, plan) =
            await EvaluationTestData.SeedCourseCohortInstructorAsync(db);
        var (student, _) = await EvaluationTestData.SeedEnrolledStudentAsync(db, cohort.Id, plan.Id);
        var rubric = await EvaluationTestData.SeedRubricAsync(db, course.Id);
        var otherRubric = await EvaluationTestData.SeedRubricAsync(db, course.Id);
        var otherCrit = await EvaluationTestData.SeedCriterionAsync(db, otherRubric.Id);

        AuthorizeAs(Guid.NewGuid(), "admin@e.a", Roles.Admin, Permissions.RubricsManage);

        // 1. Create with ar-only (en falls back to ar via TranslationExtensions) & DisplayOrder = 1
        var create1 = await _client.PostAsJsonAsync(
            $"/api/v1/admin/rubrics/{rubric.Id}/criteria",
            new CreateCriterionRequest(25m, true, [new CriterionTranslationDto("ar", "الطلاقة")]));
        create1.StatusCode.Should().Be(HttpStatusCode.Created);
        var c1 = await create1.Content.ReadFromJsonAsync<CriterionResponse>();
        c1!.DisplayOrder.Should().Be(1);
        c1.HasScores.Should().BeFalse();
        c1.Translations.Select(t => new EvaluationCriterionTranslation
        {
            LanguageCode = t.LanguageCode,
            Name = t.Name
        }).GetTranslation("en")!.Name.Should().Be("الطلاقة");

        // 2. Create with ar + en -> DisplayOrder = 2
        var create2 = await _client.PostAsJsonAsync(
            $"/api/v1/admin/rubrics/{rubric.Id}/criteria",
            new CreateCriterionRequest(50m, true, [
                new CriterionTranslationDto("ar", "الدقة"),
                new CriterionTranslationDto("en", "Accuracy")
            ]));
        create2.StatusCode.Should().Be(HttpStatusCode.Created);
        var c2 = await create2.Content.ReadFromJsonAsync<CriterionResponse>();
        c2!.DisplayOrder.Should().Be(2);

        // 3. Reorder: invalid sets fail (missing, duplicate, foreign); valid swaps [c2, c1]
        (await _client.PutAsJsonAsync(
            $"/api/v1/admin/rubrics/{rubric.Id}/criteria/reorder",
            new ReorderCriteriaRequest([c1.Id])))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await _client.PutAsJsonAsync(
            $"/api/v1/admin/rubrics/{rubric.Id}/criteria/reorder",
            new ReorderCriteriaRequest([c1.Id, c1.Id])))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await _client.PutAsJsonAsync(
            $"/api/v1/admin/rubrics/{rubric.Id}/criteria/reorder",
            new ReorderCriteriaRequest([c1.Id, otherCrit.Id])))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var reorderOk = await _client.PutAsJsonAsync(
            $"/api/v1/admin/rubrics/{rubric.Id}/criteria/reorder",
            new ReorderCriteriaRequest([c2.Id, c1.Id]));
        reorderOk.StatusCode.Should().Be(HttpStatusCode.OK);
        var reorderedList = await reorderOk.Content.ReadFromJsonAsync<List<CriterionResponse>>();
        reorderedList.Should().NotBeNull();
        reorderedList!.Select(x => x.Id).Should().ContainInOrder(c2.Id, c1.Id);
        reorderedList[0].DisplayOrder.Should().Be(1);
        reorderedList[1].DisplayOrder.Should().Be(2);

        // 4. Score c1 (leave c2 unscored for delete test)
        await EvaluationTestData.SeedEvaluationAsync(
            db,
            cohort.Id,
            student.Id,
            rubric.Id,
            instructorUser.Id.ToString(),
            new DateOnly(2026, 6, 10),
            [(c1.Id, 20m, null)]);

        var c1Detail = await _client.GetFromJsonAsync<CriterionResponse>($"/api/v1/admin/criteria/{c1.Id}");
        c1Detail!.HasScores.Should().BeTrue();

        // 5. Scored c1: changing MaxScore -> 409 Criterion.MaxScoreLocked
        var lockedRes = await _client.PutAsJsonAsync(
            $"/api/v1/admin/criteria/{c1.Id}",
            new UpdateCriterionRequest(30m, true, [new CriterionTranslationDto("ar", "الطلاقة")]));
        lockedRes.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await lockedRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title
            .Should().Be(EvaluationErrors.CriterionMaxScoreLocked);

        // 6. Scored c1: keeping MaxScore, changing IsActive/translations succeeds
        var editAllowed = await _client.PutAsJsonAsync(
            $"/api/v1/admin/criteria/{c1.Id}",
            new UpdateCriterionRequest(25m, false, [
                new CriterionTranslationDto("ar", "الطلاقة المحدثة"),
                new CriterionTranslationDto("en", "Fluency")
            ]));
        editAllowed.StatusCode.Should().Be(HttpStatusCode.OK);
        var edited = await editAllowed.Content.ReadFromJsonAsync<CriterionResponse>();
        edited!.IsActive.Should().BeFalse();
        edited.Translations.Should().HaveCount(2);

        // 7. Deleting scored c1 -> 409 Criterion.HasScores; deleting unscored c2 -> 204
        var deleteC1 = await _client.DeleteAsync($"/api/v1/admin/criteria/{c1.Id}");
        deleteC1.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await deleteC1.Content.ReadFromJsonAsync<ProblemDetails>())!.Title
            .Should().Be(EvaluationErrors.CriterionHasScores);

        var deleteC2 = await _client.DeleteAsync($"/api/v1/admin/criteria/{c2.Id}");
        deleteC2.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Criteria_AuthAndValidationRejections()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"crit_auth_{Guid.NewGuid():N}", isPublished: false);
        var rubric = await EvaluationTestData.SeedRubricAsync(db, course.Id);

        // 1. Anonymous -> 401
        _client.DefaultRequestHeaders.Authorization = null;
        (await _client.GetAsync($"/api/v1/admin/rubrics/{rubric.Id}/criteria"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // 2. Instructor -> 403
        AuthorizeAs(Guid.NewGuid(), "inst@e.a", Roles.Instructor, Permissions.EvaluationsManage);
        (await _client.GetAsync($"/api/v1/admin/rubrics/{rubric.Id}/criteria"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 3. Admin validation rejections: missing ar, MaxScore 0 / 100.01 / 10.123
        AuthorizeAs(Guid.NewGuid(), "admin@e.a", Roles.Admin, Permissions.RubricsManage);

        (await _client.PostAsJsonAsync(
            $"/api/v1/admin/rubrics/{rubric.Id}/criteria",
            new CreateCriterionRequest(10m, true, [new CriterionTranslationDto("en", "English Only")])))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        foreach (var badScore in new[] { 0m, 100.01m, 10.123m })
        {
            (await _client.PostAsJsonAsync(
                $"/api/v1/admin/rubrics/{rubric.Id}/criteria",
                new CreateCriterionRequest(badScore, true, [new CriterionTranslationDto("ar", "معيار")])))
                .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }
    }
}

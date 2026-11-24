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
using Eleven.Domain.Enrollments;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Evaluations;

[Collection("IntegrationTests")]
public class InstructorEvaluationsReadTests(CustomWebApplicationFactory factory)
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
    public async Task ReadEvaluations_FiltersPaginationDetailFallbackAndAuth()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var (course, cohort, instructorUser, _, plan) =
            await EvaluationTestData.SeedCourseCohortInstructorAsync(db);
        var (otherInstructor, _) = await PortalTestData.CreateInstructorUserAsync(db);
        var (st1, _) = await EvaluationTestData.SeedEnrolledStudentAsync(
            db, cohort.Id, plan.Id, EnrollmentStatus.Active, "Nora", "One");
        var (st2, _) = await EvaluationTestData.SeedEnrolledStudentAsync(
            db, cohort.Id, plan.Id, EnrollmentStatus.Active, "Omar", "Two");

        var rubric1 = await EvaluationTestData.SeedRubricAsync(db, course.Id, "Rubric 1");
        var r1c1 = await EvaluationTestData.SeedCriterionAsync(
            db, rubric1.Id, 10m, arName: "ع1", enName: "Fluency", displayOrder: 1);
        var r1c2 = await EvaluationTestData.SeedCriterionAsync(
            db, rubric1.Id, 10m, arName: "فقط عربي", enName: null, displayOrder: 2);

        var rubric2 = await EvaluationTestData.SeedRubricAsync(db, course.Id, "Rubric 2");
        var r2c1 = await EvaluationTestData.SeedCriterionAsync(db, rubric2.Id, 20m, arName: "م2");

        var t0 = new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);
        var e1 = await EvaluationTestData.SeedEvaluationAsync(
            db, cohort.Id, st1.Id, rubric1.Id, instructorUser.Id.ToString(),
            new DateOnly(2026, 6, 2), [(r1c1.Id, 8m, null), (r1c2.Id, 6m, null)],
            isVisible: true, createdAt: t0);
        var e2 = await EvaluationTestData.SeedEvaluationAsync(
            db, cohort.Id, st1.Id, rubric1.Id, instructorUser.Id.ToString(),
            new DateOnly(2026, 6, 10), [(r1c1.Id, 9m, "Great"), (r1c2.Id, 9m, null)],
            isVisible: false, createdAt: t0.AddHours(1));
        var e3 = await EvaluationTestData.SeedEvaluationAsync(
            db, cohort.Id, st2.Id, rubric2.Id, instructorUser.Id.ToString(),
            new DateOnly(2026, 6, 15), [(r2c1.Id, 15m, null)],
            isVisible: true, createdAt: t0.AddHours(2));

        // 1. Anonymous -> 401; non-owner instructor -> 403 on both endpoints
        _client.DefaultRequestHeaders.Authorization = null;
        (await _client.GetAsync($"/api/v1/instructor/cohorts/{cohort.Id}/evaluations"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await _client.GetAsync($"/api/v1/instructor/evaluations/{e1.Id}"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        AuthorizeAs(otherInstructor.Id, otherInstructor.Email!, Roles.Instructor, Permissions.EvaluationsManage);
        (await _client.GetAsync($"/api/v1/instructor/cohorts/{cohort.Id}/evaluations"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await _client.GetAsync($"/api/v1/instructor/evaluations/{e1.Id}"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 2. Owner instructor: unfiltered list ordered by EvaluationDate desc (e3, e2, e1) & includes drafts
        AuthorizeAs(instructorUser.Id, instructorUser.Email!, Roles.Instructor, Permissions.EvaluationsManage);
        var allPage = await _client.GetFromJsonAsync<PagedResult<InstructorEvaluationListItemDto>>(
            $"/api/v1/instructor/cohorts/{cohort.Id}/evaluations");
        allPage!.TotalCount.Should().Be(3);
        allPage.Items.Select(x => x.Id).Should().ContainInOrder(e3.Id, e2.Id, e1.Id);
        allPage.Items[2].OverallPercentage.Should().Be(70.00m);

        // 3. Filters: studentId, rubricId, isVisible, from/to, pagination
        var byStudent = await _client.GetFromJsonAsync<PagedResult<InstructorEvaluationListItemDto>>(
            $"/api/v1/instructor/cohorts/{cohort.Id}/evaluations?studentId={st1.Id}");
        byStudent!.TotalCount.Should().Be(2);

        var byRubric = await _client.GetFromJsonAsync<PagedResult<InstructorEvaluationListItemDto>>(
            $"/api/v1/instructor/cohorts/{cohort.Id}/evaluations?rubricId={rubric2.Id}");
        byRubric!.Items.Select(x => x.Id).Should().Equal(e3.Id);

        var draftsOnly = await _client.GetFromJsonAsync<PagedResult<InstructorEvaluationListItemDto>>(
            $"/api/v1/instructor/cohorts/{cohort.Id}/evaluations?isVisible=false");
        draftsOnly!.Items.Select(x => x.Id).Should().Equal(e2.Id);

        var dateRange = await _client.GetFromJsonAsync<PagedResult<InstructorEvaluationListItemDto>>(
            $"/api/v1/instructor/cohorts/{cohort.Id}/evaluations?from=2026-06-05&to=2026-06-12");
        dateRange!.Items.Select(x => x.Id).Should().Equal(e2.Id);

        var page2 = await _client.GetFromJsonAsync<PagedResult<InstructorEvaluationListItemDto>>(
            $"/api/v1/instructor/cohorts/{cohort.Id}/evaluations?page=2&pageSize=2");
        page2!.Items.Select(x => x.Id).Should().Equal(e1.Id);

        // 4. Detail with ?lang=en + ar fallback + rowVersion
        var detail = await _client.GetFromJsonAsync<EvaluationDetailResponse>(
            $"/api/v1/instructor/evaluations/{e2.Id}?lang=en");
        detail.Should().NotBeNull();
        detail!.RowVersion.Should().NotBeNullOrWhiteSpace();
        detail.OverallPercentage.Should().Be(90.00m);
        detail.Scores[0].CriterionName.Should().Be("Fluency");
        detail.Scores[1].CriterionName.Should().Be("فقط عربي");

        // 5. Unknown evaluation id -> 404
        (await _client.GetAsync($"/api/v1/instructor/evaluations/{Guid.NewGuid()}"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);

        // 6. Admin bypass -> 200 on both
        AuthorizeAs(Guid.NewGuid(), "admin@e.a", Roles.Admin, Permissions.EvaluationsManage, Permissions.CohortsAccessAny);
        (await _client.GetAsync($"/api/v1/instructor/cohorts/{cohort.Id}/evaluations"))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await _client.GetAsync($"/api/v1/instructor/evaluations/{e1.Id}"))
            .StatusCode.Should().Be(HttpStatusCode.OK);
    }
}

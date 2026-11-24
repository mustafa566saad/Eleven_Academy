using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Evaluations.DTOs;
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
public class MeEvaluationProgressTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory = factory;
    private readonly HttpClient _client = factory.CreateClient();
    private readonly IConfiguration _config = factory.Services.GetRequiredService<IConfiguration>();

    private string BuildJwt(Guid userId, string email)
    {
        var jwt = _config.GetSection("Jwt");
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt["Key"]!));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Email, email),
            new(ClaimTypes.Role, Roles.Student)
        };

        var token = new JwtSecurityToken(
            issuer: jwt["Issuer"],
            audience: jwt["Audience"],
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private void AuthorizeAs(Guid userId, string email)
    {
        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", BuildJwt(userId, email));
    }

    [Fact]
    public async Task Progress_SeriesSortingSameDateDuplicatesLangFallbackFiltersAndIsolation()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var (course1, cohort1, instUser, _, plan1) =
            await EvaluationTestData.SeedCourseCohortInstructorAsync(db);
        var (course2, cohort2, _, _, plan2) =
            await EvaluationTestData.SeedCourseCohortInstructorAsync(db);

        var (st, _) = await EvaluationTestData.SeedEnrolledStudentAsync(
            db, cohort1.Id, plan1.Id, EnrollmentStatus.Cancelled);
        await EnrollmentTestData.SeedEnrollmentAsync(db, st.Id, cohort2.Id, plan2.Id, EnrollmentStatus.Active);
        var (otherSt, _) = await EvaluationTestData.SeedEnrolledStudentAsync(
            db, cohort1.Id, plan1.Id, EnrollmentStatus.Active);
        var (noEvalSt, _) = await EvaluationTestData.SeedEnrolledStudentAsync(
            db, cohort1.Id, plan1.Id, EnrollmentStatus.Active);

        var rubric1 = await EvaluationTestData.SeedRubricAsync(db, course1.Id);
        var c1 = await EvaluationTestData.SeedCriterionAsync(
            db, rubric1.Id, 10m, arName: "الوضوح", enName: "Clarity", displayOrder: 1);
        var c2 = await EvaluationTestData.SeedCriterionAsync(
            db, rubric1.Id, 20m, arName: "فقط عربي", enName: null, displayOrder: 2);

        var rubric2 = await EvaluationTestData.SeedRubricAsync(db, course2.Id);
        var cOtherCohort = await EvaluationTestData.SeedCriterionAsync(
            db, rubric2.Id, 15m, arName: "آخر", enName: "Other", displayOrder: 1);

        // 1. Anonymous -> 401
        _client.DefaultRequestHeaders.Authorization = null;
        (await _client.GetAsync("/api/v1/me/evaluations/progress"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // 2. Draft only -> empty series for noEvalSt
        await EvaluationTestData.SeedEvaluationAsync(
            db, cohort1.Id, noEvalSt.Id, rubric1.Id, instUser.Id.ToString(),
            new DateOnly(2026, 6, 1), [(c1.Id, 9m, null), (c2.Id, 18m, null)],
            isVisible: false);

        AuthorizeAs(noEvalSt.Id, noEvalSt.Email!);
        var emptyRes = await _client.GetFromJsonAsync<EvaluationProgressResponse>("/api/v1/me/evaluations/progress");
        emptyRes!.Series.Should().BeEmpty();

        // 3. Seed multiple dates + same-date duplicate (createdAt decides order) + draft + other student + cohort2
        var tBase = new DateTimeOffset(2026, 6, 1, 9, 0, 0, TimeSpan.Zero);
        await EvaluationTestData.SeedEvaluationAsync(
            db, cohort1.Id, st.Id, rubric1.Id, instUser.Id.ToString(),
            new DateOnly(2026, 6, 10), [(c1.Id, 7m, null), (c2.Id, 14m, null)],
            isVisible: true, createdAt: tBase.AddHours(1));
        await EvaluationTestData.SeedEvaluationAsync(
            db, cohort1.Id, st.Id, rubric1.Id, instUser.Id.ToString(),
            new DateOnly(2026, 6, 10), [(c1.Id, 8m, null), (c2.Id, 16m, null)],
            isVisible: true, createdAt: tBase.AddHours(2));
        await EvaluationTestData.SeedEvaluationAsync(
            db, cohort1.Id, st.Id, rubric1.Id, instUser.Id.ToString(),
            new DateOnly(2026, 6, 2), [(c1.Id, 5m, null), (c2.Id, 10m, null)],
            isVisible: true, createdAt: tBase);
        await EvaluationTestData.SeedEvaluationAsync(
            db, cohort1.Id, st.Id, rubric1.Id, instUser.Id.ToString(),
            new DateOnly(2026, 6, 15), [(c1.Id, 10m, null), (c2.Id, 20m, null)],
            isVisible: false, createdAt: tBase.AddHours(3)); // draft excluded
        await EvaluationTestData.SeedEvaluationAsync(
            db, cohort2.Id, st.Id, rubric2.Id, instUser.Id.ToString(),
            new DateOnly(2026, 6, 20), [(cOtherCohort.Id, 12m, null)],
            isVisible: true, createdAt: tBase.AddHours(4));
        await EvaluationTestData.SeedEvaluationAsync(
            db, cohort1.Id, otherSt.Id, rubric1.Id, instUser.Id.ToString(),
            new DateOnly(2026, 6, 5), [(c1.Id, 9m, null), (c2.Id, 19m, null)],
            isVisible: true, createdAt: tBase); // other student excluded

        AuthorizeAs(st.Id, st.Email!);

        // Filter cohort1 with ?lang=en (c2 falls back to ar)
        var enRes = await _client.GetFromJsonAsync<EvaluationProgressResponse>(
            $"/api/v1/me/evaluations/progress?cohortId={cohort1.Id}&lang=en");
        enRes!.Series.Should().HaveCount(2);
        enRes.Series[0].CriterionId.Should().Be(c1.Id);
        enRes.Series[0].CriterionName.Should().Be("Clarity");
        enRes.Series[0].MaxScore.Should().Be(10m);
        enRes.Series[0].DataPoints.Should().ContainInOrder(
            new ProgressPointDto(new DateOnly(2026, 6, 2), 5m),
            new ProgressPointDto(new DateOnly(2026, 6, 10), 7m),
            new ProgressPointDto(new DateOnly(2026, 6, 10), 8m));

        enRes.Series[1].CriterionId.Should().Be(c2.Id);
        enRes.Series[1].CriterionName.Should().Be("فقط عربي");
        enRes.Series[1].MaxScore.Should().Be(20m);
        enRes.Series[1].DataPoints.Should().ContainInOrder(
            new ProgressPointDto(new DateOnly(2026, 6, 2), 10m),
            new ProgressPointDto(new DateOnly(2026, 6, 10), 14m),
            new ProgressPointDto(new DateOnly(2026, 6, 10), 16m));

        // ?lang=ar
        var arRes = await _client.GetFromJsonAsync<EvaluationProgressResponse>(
            $"/api/v1/me/evaluations/progress?cohortId={cohort1.Id}&lang=ar");
        arRes!.Series[0].CriterionName.Should().Be("الوضوح");

        // from/to filters isolate cohort2 or subset
        var rangeRes = await _client.GetFromJsonAsync<EvaluationProgressResponse>(
            "/api/v1/me/evaluations/progress?from=2026-06-15&to=2026-06-25");
        rangeRes!.Series.Should().ContainSingle(s => s.CriterionId == cOtherCohort.Id);
    }
}

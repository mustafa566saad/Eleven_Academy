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
public class CreateEvaluationTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory = factory;
    private readonly HttpClient _client = factory.CreateClient();
    private readonly IConfiguration _config = factory.Services.GetRequiredService<IConfiguration>();
    private readonly FakeDateTimeProvider _clock = factory.Services.GetRequiredService<FakeDateTimeProvider>();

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
    public async Task CreateEvaluation_DraftPublishMultipleSameDateAndPercentageRounding()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var startDate = new DateOnly(2026, 6, 1);
        var (course, cohort, instructorUser, _, plan) =
            await EvaluationTestData.SeedCourseCohortInstructorAsync(db, startDate);
        var (student, _) = await EvaluationTestData.SeedEnrolledStudentAsync(
            db, cohort.Id, plan.Id, EnrollmentStatus.Active, "Layla", "Hassan");

        var rubric = await EvaluationTestData.SeedRubricAsync(db, course.Id, "Main Rubric");
        var c1 = await EvaluationTestData.SeedCriterionAsync(db, rubric.Id, 3m, arName: "ع1", enName: "C1", displayOrder: 1);
        var c2 = await EvaluationTestData.SeedCriterionAsync(db, rubric.Id, 6m, arName: "ع2", enName: "C2", displayOrder: 2);

        var previousNow = _clock.UtcNowOffset;
        try
        {
            var evalUtc = new DateTimeOffset(2026, 6, 10, 12, 0, 0, TimeSpan.Zero);
            _clock.SetUtcNow(evalUtc);
            AuthorizeAs(instructorUser.Id, instructorUser.Email!, Roles.Instructor, Permissions.EvaluationsManage);

            // 1. Draft (isVisible = false) -> PublishedAt == null, OverallPercentage = (2+4)/(3+6)*100 = 66.67
            var draftRes = await _client.PostAsJsonAsync(
                "/api/v1/instructor/evaluations?lang=en",
                new CreateEvaluationRequest(
                    cohort.Id,
                    student.Id,
                    rubric.Id,
                    new DateOnly(2026, 6, 10),
                    "Good progress",
                    false,
                    [new ScoreInputDto(c1.Id, 2m, "Nice"), new ScoreInputDto(c2.Id, 4m)]));
            draftRes.StatusCode.Should().Be(HttpStatusCode.Created);
            var draftDto = await draftRes.Content.ReadFromJsonAsync<EvaluationDetailResponse>();
            draftDto!.IsVisible.Should().BeFalse();
            draftDto.PublishedAt.Should().BeNull();
            draftDto.OverallPercentage.Should().Be(66.67m);
            draftDto.StudentName.Should().Be("Layla Hassan");
            draftDto.Scores.Should().HaveCount(2);

            // 2. Second evaluation same student & same date, direct publish (isVisible = true) -> PublishedAt set
            var pubRes = await _client.PostAsJsonAsync(
                "/api/v1/instructor/evaluations?lang=en",
                new CreateEvaluationRequest(
                    cohort.Id,
                    student.Id,
                    rubric.Id,
                    new DateOnly(2026, 6, 10),
                    "Second check",
                    true,
                    [new ScoreInputDto(c1.Id, 3m), new ScoreInputDto(c2.Id, 6m)]));
            pubRes.StatusCode.Should().Be(HttpStatusCode.Created);
            var pubDto = await pubRes.Content.ReadFromJsonAsync<EvaluationDetailResponse>();
            pubDto!.Id.Should().NotBe(draftDto.Id);
            pubDto.IsVisible.Should().BeTrue();
            pubDto.PublishedAt.Should().Be(evalUtc);
            pubDto.OverallPercentage.Should().Be(100.00m);

            // 3. Admin bypass (cohorts.access.any)
            AuthorizeAs(
                Guid.NewGuid(),
                "admin@e.a",
                Roles.Admin,
                Permissions.EvaluationsManage,
                Permissions.CohortsAccessAny);
            var adminRes = await _client.PostAsJsonAsync(
                "/api/v1/instructor/evaluations",
                new CreateEvaluationRequest(
                    cohort.Id,
                    student.Id,
                    rubric.Id,
                    new DateOnly(2026, 6, 10),
                    null,
                    false,
                    [new ScoreInputDto(c1.Id, 1m), new ScoreInputDto(c2.Id, 2m)]));
            adminRes.StatusCode.Should().Be(HttpStatusCode.Created);
        }
        finally
        {
            _clock.SetUtcNow(previousNow);
        }
    }

    [Fact]
    public async Task CreateEvaluation_RejectsInvalidAuthEligibilityRubricDatesAndScores()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var startDate = new DateOnly(2026, 6, 1);
        var (course, cohort, instructorUser, _, plan) =
            await EvaluationTestData.SeedCourseCohortInstructorAsync(db, startDate);
        var (otherCourse, _, _, _, _) = await EvaluationTestData.SeedCourseCohortInstructorAsync(db, startDate);
        var (otherInstructor, _) = await PortalTestData.CreateInstructorUserAsync(db);

        var (activeSt, _) = await EvaluationTestData.SeedEnrolledStudentAsync(db, cohort.Id, plan.Id, EnrollmentStatus.Active);
        var (suspendedSt, _) = await EvaluationTestData.SeedEnrolledStudentAsync(db, cohort.Id, plan.Id, EnrollmentStatus.Suspended);
        var (cancelledSt, _) = await EvaluationTestData.SeedEnrolledStudentAsync(db, cohort.Id, plan.Id, EnrollmentStatus.Cancelled);
        var unenrolledSt = await EnrollmentTestData.SeedStudentUserAsync(db, $"un_{Guid.NewGuid():N}@e.a");

        var activeRubric = await EvaluationTestData.SeedRubricAsync(db, course.Id, isActive: true);
        var cActive = await EvaluationTestData.SeedCriterionAsync(db, activeRubric.Id, 10m, isActive: true, displayOrder: 1);
        var cInactive = await EvaluationTestData.SeedCriterionAsync(db, activeRubric.Id, 10m, isActive: false, displayOrder: 2);
        var inactiveRubric = await EvaluationTestData.SeedRubricAsync(db, course.Id, isActive: false);
        var foreignRubric = await EvaluationTestData.SeedRubricAsync(db, otherCourse.Id, isActive: true);

        var validScores = new[] { new ScoreInputDto(cActive.Id, 8m) };

        var previousNow = _clock.UtcNowOffset;
        try
        {
            _clock.SetUtcNow(new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.Zero));
            var evalDate = new DateOnly(2026, 6, 10);

            // 1. Anonymous -> 401; Student -> 403; Non-owner instructor -> 403
            _client.DefaultRequestHeaders.Authorization = null;
            (await _client.PostAsJsonAsync("/api/v1/instructor/evaluations",
                new CreateEvaluationRequest(cohort.Id, activeSt.Id, activeRubric.Id, evalDate, null, false, validScores)))
                .StatusCode.Should().Be(HttpStatusCode.Unauthorized);

            AuthorizeAs(activeSt.Id, activeSt.Email!, Roles.Student);
            (await _client.PostAsJsonAsync("/api/v1/instructor/evaluations",
                new CreateEvaluationRequest(cohort.Id, activeSt.Id, activeRubric.Id, evalDate, null, false, validScores)))
                .StatusCode.Should().Be(HttpStatusCode.Forbidden);

            AuthorizeAs(otherInstructor.Id, otherInstructor.Email!, Roles.Instructor, Permissions.EvaluationsManage);
            (await _client.PostAsJsonAsync("/api/v1/instructor/evaluations",
                new CreateEvaluationRequest(cohort.Id, activeSt.Id, activeRubric.Id, evalDate, null, false, validScores)))
                .StatusCode.Should().Be(HttpStatusCode.Forbidden);

            // Owner instructor checks
            AuthorizeAs(instructorUser.Id, instructorUser.Email!, Roles.Instructor, Permissions.EvaluationsManage);

            // 2. Suspended / Cancelled / Unenrolled -> 409 Evaluation.StudentNotEligible
            foreach (var badStudentId in new[] { suspendedSt.Id, cancelledSt.Id, unenrolledSt.Id })
            {
                var r = await _client.PostAsJsonAsync("/api/v1/instructor/evaluations",
                    new CreateEvaluationRequest(cohort.Id, badStudentId, activeRubric.Id, evalDate, null, false, validScores));
                r.StatusCode.Should().Be(HttpStatusCode.Conflict);
                (await r.Content.ReadFromJsonAsync<ProblemDetails>())!.Title
                    .Should().Be(EvaluationErrors.EvaluationStudentNotEligible);
            }

            // 3. Inactive rubric -> 409 Rubric.Inactive; foreign rubric -> 409 Rubric.CourseMismatch
            var inactiveRubricRes = await _client.PostAsJsonAsync("/api/v1/instructor/evaluations",
                new CreateEvaluationRequest(cohort.Id, activeSt.Id, inactiveRubric.Id, evalDate, null, false, validScores));
            inactiveRubricRes.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await inactiveRubricRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title
                .Should().Be(EvaluationErrors.RubricInactive);

            var foreignRubricRes = await _client.PostAsJsonAsync("/api/v1/instructor/evaluations",
                new CreateEvaluationRequest(cohort.Id, activeSt.Id, foreignRubric.Id, evalDate, null, false, validScores));
            foreignRubricRes.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await foreignRubricRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title
                .Should().Be(EvaluationErrors.RubricCourseMismatch);

            // 4. Future date & date before cohort StartDate -> 409 Evaluation.InvalidDate
            foreach (var badDate in new[] { new DateOnly(2026, 6, 16), new DateOnly(2026, 5, 31) })
            {
                var dRes = await _client.PostAsJsonAsync("/api/v1/instructor/evaluations",
                    new CreateEvaluationRequest(cohort.Id, activeSt.Id, activeRubric.Id, badDate, null, false, validScores));
                dRes.StatusCode.Should().Be(HttpStatusCode.Conflict);
                (await dRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title
                    .Should().Be(EvaluationErrors.EvaluationInvalidDate);
            }

            // 5. Missing active criterion, inactive criterion scored, score > MaxScore, duplicate criterionId -> 400
            var badScorePayloads = new[]
            {
                Array.Empty<ScoreInputDto>(),
                [new ScoreInputDto(cActive.Id, 8m), new ScoreInputDto(cInactive.Id, 5m)],
                [new ScoreInputDto(cActive.Id, 11m)],
                [new ScoreInputDto(cActive.Id, 8m), new ScoreInputDto(cActive.Id, 9m)]
            };

            foreach (var scores in badScorePayloads)
            {
                var sRes = await _client.PostAsJsonAsync("/api/v1/instructor/evaluations",
                    new CreateEvaluationRequest(cohort.Id, activeSt.Id, activeRubric.Id, evalDate, null, false, scores));
                sRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            }
        }
        finally
        {
            _clock.SetUtcNow(previousNow);
        }
    }
}

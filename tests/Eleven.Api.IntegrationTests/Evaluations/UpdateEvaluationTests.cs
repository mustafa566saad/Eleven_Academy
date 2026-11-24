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
using Eleven.Domain.Entities;
using Eleven.Domain.Evaluations;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Evaluations;

[Collection("IntegrationTests")]
public class UpdateEvaluationTests(CustomWebApplicationFactory factory)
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
    public async Task UpdateEvaluation_VisibilityTransitionsInactivePreservationSecondInstructorAndConcurrency()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var startDate = new DateOnly(2026, 6, 1);
        var (course, cohort, instructor1, _, plan) =
            await EvaluationTestData.SeedCourseCohortInstructorAsync(db, startDate);

        // Assign a second instructor to the same course
        var (instructor2, inst2Entity) = await PortalTestData.CreateInstructorUserAsync(db);
        db.CourseInstructors.Add(new CourseInstructor
        {
            CourseId = course.Id,
            InstructorId = inst2Entity.Id,
            DisplayOrder = 2,
            IsPrimary = false
        });
        await db.SaveChangesAsync();

        var (otherInstructor, _) = await PortalTestData.CreateInstructorUserAsync(db);
        var (student, _) = await EvaluationTestData.SeedEnrolledStudentAsync(db, cohort.Id, plan.Id, EnrollmentStatus.Active);

        var rubric = await EvaluationTestData.SeedRubricAsync(db, course.Id);
        var c1 = await EvaluationTestData.SeedCriterionAsync(db, rubric.Id, 10m, arName: "ع1", enName: "C1", displayOrder: 1);
        var c2 = await EvaluationTestData.SeedCriterionAsync(db, rubric.Id, 10m, arName: "ع2", enName: "C2", displayOrder: 2);

        var previousNow = _clock.UtcNowOffset;
        try
        {
            var tCreate = new DateTimeOffset(2026, 6, 10, 10, 0, 0, TimeSpan.Zero);
            _clock.SetUtcNow(tCreate);
            AuthorizeAs(instructor1.Id, instructor1.Email!, Roles.Instructor, Permissions.EvaluationsManage);

            // Create draft
            var createRes = await _client.PostAsJsonAsync(
                "/api/v1/instructor/evaluations?lang=en",
                new CreateEvaluationRequest(
                    cohort.Id,
                    student.Id,
                    rubric.Id,
                    new DateOnly(2026, 6, 10),
                    "Draft",
                    false,
                    [new ScoreInputDto(c1.Id, 6m), new ScoreInputDto(c2.Id, 8m)]));
            createRes.StatusCode.Should().Be(HttpStatusCode.Created);
            var created = await createRes.Content.ReadFromJsonAsync<EvaluationDetailResponse>();
            created!.PublishedAt.Should().BeNull();
            created.RowVersion.Should().NotBeNullOrWhiteSpace();
            var staleRowVersion = created.RowVersion;

            // Non-owner instructor -> 403
            AuthorizeAs(otherInstructor.Id, otherInstructor.Email!, Roles.Instructor, Permissions.EvaluationsManage);
            (await _client.PutAsJsonAsync(
                $"/api/v1/instructor/evaluations/{created.Id}",
                new UpdateEvaluationRequest(
                    new DateOnly(2026, 6, 10), "Hack", true, staleRowVersion,
                    [new ScoreInputDto(c1.Id, 6m), new ScoreInputDto(c2.Id, 8m)])))
                .StatusCode.Should().Be(HttpStatusCode.Forbidden);

            // Second instructor of same cohort publishes draft -> PublishedAt set to tPublish
            var tPublish = tCreate.AddHours(2);
            _clock.SetUtcNow(tPublish);
            AuthorizeAs(instructor2.Id, instructor2.Email!, Roles.Instructor, Permissions.EvaluationsManage);
            var pubRes = await _client.PutAsJsonAsync(
                $"/api/v1/instructor/evaluations/{created.Id}",
                new UpdateEvaluationRequest(
                    new DateOnly(2026, 6, 10), "Published", true, staleRowVersion,
                    [new ScoreInputDto(c1.Id, 7m), new ScoreInputDto(c2.Id, 9m)]));
            pubRes.StatusCode.Should().Be(HttpStatusCode.OK);
            var published = await pubRes.Content.ReadFromJsonAsync<EvaluationDetailResponse>();
            published!.IsVisible.Should().BeTrue();
            published.PublishedAt.Should().Be(tPublish);
            published.RowVersion.Should().NotBe(staleRowVersion);

            // Stale RowVersion -> 409 Evaluation.ConcurrencyConflict
            var staleRes = await _client.PutAsJsonAsync(
                $"/api/v1/instructor/evaluations/{created.Id}",
                new UpdateEvaluationRequest(
                    new DateOnly(2026, 6, 10), "Stale", true, staleRowVersion,
                    [new ScoreInputDto(c1.Id, 7m), new ScoreInputDto(c2.Id, 9m)]));
            staleRes.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await staleRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title
                .Should().Be(EvaluationErrors.EvaluationConcurrencyConflict);

            // Published -> Hidden keeps PublishedAt
            var tHide = tPublish.AddHours(1);
            _clock.SetUtcNow(tHide);
            var hideRes = await _client.PutAsJsonAsync(
                $"/api/v1/instructor/evaluations/{created.Id}",
                new UpdateEvaluationRequest(
                    new DateOnly(2026, 6, 10), "Hidden", false, published.RowVersion,
                    [new ScoreInputDto(c1.Id, 7m), new ScoreInputDto(c2.Id, 9m)]));
            hideRes.StatusCode.Should().Be(HttpStatusCode.OK);
            var hidden = await hideRes.Content.ReadFromJsonAsync<EvaluationDetailResponse>();
            hidden!.IsVisible.Should().BeFalse();
            hidden.PublishedAt.Should().Be(tPublish);

            // Deactivate c2, then republish with only c1 -> c2 score (9/10) preserved in DB and overallPercentage = (10+9)/20 = 95.00
            var c2Entity = await db.EvaluationCriteria.FirstAsync(x => x.Id == c2.Id);
            c2Entity.IsActive = false;
            await db.SaveChangesAsync();

            var tRepublish = tHide.AddHours(1);
            _clock.SetUtcNow(tRepublish);
            var repubRes = await _client.PutAsJsonAsync(
                $"/api/v1/instructor/evaluations/{created.Id}",
                new UpdateEvaluationRequest(
                    new DateOnly(2026, 6, 10), "Republished", true, hidden.RowVersion,
                    [new ScoreInputDto(c1.Id, 10m)]));
            repubRes.StatusCode.Should().Be(HttpStatusCode.OK);
            var republished = await repubRes.Content.ReadFromJsonAsync<EvaluationDetailResponse>();
            republished!.IsVisible.Should().BeTrue();
            republished.PublishedAt.Should().Be(tPublish);
            republished.Scores.Should().HaveCount(2);
            republished.Scores.Should().Contain(s => s.CriterionId == c2.Id && s.Score == 9m);
            republished.OverallPercentage.Should().Be(95.00m);
        }
        finally
        {
            _clock.SetUtcNow(previousNow);
        }
    }

    [Fact]
    public async Task UpdateEvaluation_AuthAndValidationErrors()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var startDate = new DateOnly(2026, 6, 1);
        var (course, cohort, instructorUser, _, plan) =
            await EvaluationTestData.SeedCourseCohortInstructorAsync(db, startDate);
        var (student, _) = await EvaluationTestData.SeedEnrolledStudentAsync(db, cohort.Id, plan.Id);
        var (rubric, criteria) = await EvaluationTestData.SeedRubricWithCriteriaAsync(db, course.Id, 2, 10m);
        var eval = await EvaluationTestData.SeedEvaluationAsync(
            db,
            cohort.Id,
            student.Id,
            rubric.Id,
            instructorUser.Id.ToString(),
            new DateOnly(2026, 6, 5),
            [(criteria[0].Id, 5m, null), (criteria[1].Id, 5m, null)]);
        var rv = Convert.ToBase64String(eval.RowVersion);

        var previousNow = _clock.UtcNowOffset;
        try
        {
            _clock.SetUtcNow(new DateTimeOffset(2026, 6, 10, 12, 0, 0, TimeSpan.Zero));

            // Anonymous -> 401
            _client.DefaultRequestHeaders.Authorization = null;
            (await _client.PutAsJsonAsync(
                $"/api/v1/instructor/evaluations/{eval.Id}",
                new UpdateEvaluationRequest(new DateOnly(2026, 6, 5), null, false, rv,
                    [new ScoreInputDto(criteria[0].Id, 5m), new ScoreInputDto(criteria[1].Id, 5m)])))
                .StatusCode.Should().Be(HttpStatusCode.Unauthorized);

            AuthorizeAs(instructorUser.Id, instructorUser.Email!, Roles.Instructor, Permissions.EvaluationsManage);

            // Missing active criterion -> 400
            (await _client.PutAsJsonAsync(
                $"/api/v1/instructor/evaluations/{eval.Id}",
                new UpdateEvaluationRequest(new DateOnly(2026, 6, 5), null, false, rv,
                    [new ScoreInputDto(criteria[0].Id, 5m)])))
                .StatusCode.Should().Be(HttpStatusCode.BadRequest);

            // Score > MaxScore -> 400
            (await _client.PutAsJsonAsync(
                $"/api/v1/instructor/evaluations/{eval.Id}",
                new UpdateEvaluationRequest(new DateOnly(2026, 6, 5), null, false, rv,
                    [new ScoreInputDto(criteria[0].Id, 11m), new ScoreInputDto(criteria[1].Id, 5m)])))
                .StatusCode.Should().Be(HttpStatusCode.BadRequest);

            // Future date -> 409 Evaluation.InvalidDate
            var futureRes = await _client.PutAsJsonAsync(
                $"/api/v1/instructor/evaluations/{eval.Id}",
                new UpdateEvaluationRequest(new DateOnly(2026, 6, 11), null, false, rv,
                    [new ScoreInputDto(criteria[0].Id, 5m), new ScoreInputDto(criteria[1].Id, 5m)]));
            futureRes.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await futureRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title
                .Should().Be(EvaluationErrors.EvaluationInvalidDate);
        }
        finally
        {
            _clock.SetUtcNow(previousNow);
        }
    }
}

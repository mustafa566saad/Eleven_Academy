using System.Diagnostics;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Evaluations.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Enrollments;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Evaluations;

[Collection("IntegrationTests")]
public class StudentEvaluationsTests(CustomWebApplicationFactory factory)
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
    public async Task StudentEvaluations_OwnVisibleOnlyHistoryAcrossStatusesFiltersAndLang()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var (course1, cohort1, instUser, _, plan1) =
            await EvaluationTestData.SeedCourseCohortInstructorAsync(db);
        var (course2, cohort2, _, _, plan2) =
            await EvaluationTestData.SeedCourseCohortInstructorAsync(db);

        // Give course1 ar-only translation so ?lang=en falls back to ar
        var c1Translations = await db.CourseTranslations
            .Where(t => t.CourseId == course1.Id)
            .ToListAsync();
        var enTrans = c1Translations.FirstOrDefault(t => t.LanguageCode == SupportedLanguages.English);
        if (enTrans is not null)
        {
            db.CourseTranslations.Remove(enTrans);
            await db.SaveChangesAsync();
        }
        var arCourseTitle = c1Translations.First(t => t.LanguageCode == SupportedLanguages.Arabic).Title;

        var (st1, st1Enrollment) = await EvaluationTestData.SeedEnrolledStudentAsync(
            db, cohort1.Id, plan1.Id, EnrollmentStatus.Cancelled);
        await EnrollmentTestData.SeedEnrollmentAsync(db, st1.Id, cohort2.Id, plan2.Id, EnrollmentStatus.Suspended);
        await EnrollmentTestData.SeedInstallmentAsync(
            db, st1Enrollment.Id, 1, DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-30)),
            1000m, 0m, InstallmentStatus.Overdue);

        var (otherStudent, _) = await EvaluationTestData.SeedEnrolledStudentAsync(
            db, cohort1.Id, plan1.Id, EnrollmentStatus.Active);

        var rubric1 = await EvaluationTestData.SeedRubricAsync(db, course1.Id, "Rubric 1");
        var r1c1 = await EvaluationTestData.SeedCriterionAsync(db, rubric1.Id, 10m, arName: "الوضوح", enName: "Clarity", displayOrder: 1);
        var r1c2 = await EvaluationTestData.SeedCriterionAsync(db, rubric1.Id, 10m, arName: "فقط عربي", enName: null, displayOrder: 2);

        var rubric2 = await EvaluationTestData.SeedRubricAsync(db, course2.Id, "Rubric 2");
        var r2c1 = await EvaluationTestData.SeedCriterionAsync(db, rubric2.Id, 20m, arName: "م2", enName: "C2");

        var visible1 = await EvaluationTestData.SeedEvaluationAsync(
            db, cohort1.Id, st1.Id, rubric1.Id, instUser.Id.ToString(),
            new DateOnly(2026, 6, 5), [(r1c1.Id, 8m, "Good"), (r1c2.Id, 6m, null)],
            comments: "Well done", isVisible: true);
        var visible2 = await EvaluationTestData.SeedEvaluationAsync(
            db, cohort2.Id, st1.Id, rubric2.Id, instUser.Id.ToString(),
            new DateOnly(2026, 6, 12), [(r2c1.Id, 18m, null)],
            isVisible: true);
        var draftHidden = await EvaluationTestData.SeedEvaluationAsync(
            db, cohort1.Id, st1.Id, rubric1.Id, instUser.Id.ToString(),
            new DateOnly(2026, 6, 15), [(r1c1.Id, 5m, null), (r1c2.Id, 5m, null)],
            isVisible: false);
        var otherVisible = await EvaluationTestData.SeedEvaluationAsync(
            db, cohort1.Id, otherStudent.Id, rubric1.Id, instUser.Id.ToString(),
            new DateOnly(2026, 6, 10), [(r1c1.Id, 9m, null), (r1c2.Id, 9m, null)],
            isVisible: true);

        // 1. Anonymous -> 401
        _client.DefaultRequestHeaders.Authorization = null;
        (await _client.GetAsync("/api/v1/me/evaluations")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await _client.GetAsync($"/api/v1/me/evaluations/{visible1.Id}")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // 2. Turn EnforcePaymentBlock ON: Cancelled/Suspended/Overdue student STILL gets 200
        await db.SiteSettings
            .Where(s => s.Key == "EnforcePaymentBlock")
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Value, "true"));
        try
        {
            AuthorizeAs(st1.Id, st1.Email!);

            // List sees only own visible (visible2, visible1), not draftHidden or otherVisible
            var list = await _client.GetFromJsonAsync<PagedResult<StudentEvaluationListItemDto>>(
                "/api/v1/me/evaluations?lang=en");
            list!.TotalCount.Should().Be(2);
            list.Items.Select(i => i.Id).Should().ContainInOrder(visible2.Id, visible1.Id);
            list.Items[1].CourseTitle.Should().Be(arCourseTitle); // ar fallback

            // Filter by cohortId & from/to
            var byCohort = await _client.GetFromJsonAsync<PagedResult<StudentEvaluationListItemDto>>(
                $"/api/v1/me/evaluations?cohortId={cohort1.Id}");
            byCohort!.Items.Select(i => i.Id).Should().Equal(visible1.Id);

            var byDates = await _client.GetFromJsonAsync<PagedResult<StudentEvaluationListItemDto>>(
                "/api/v1/me/evaluations?from=2026-06-10&to=2026-06-15");
            byDates!.Items.Select(i => i.Id).Should().Equal(visible2.Id);

            // Hidden draft & another student's evaluation -> 404
            (await _client.GetAsync($"/api/v1/me/evaluations/{draftHidden.Id}"))
                .StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await _client.GetAsync($"/api/v1/me/evaluations/{otherVisible.Id}"))
                .StatusCode.Should().Be(HttpStatusCode.NotFound);

            // Detail with ?lang=en + ar fallback + evaluator name
            var detail = await _client.GetFromJsonAsync<StudentEvaluationDetailDto>(
                $"/api/v1/me/evaluations/{visible1.Id}?lang=en");
            detail!.CourseTitle.Should().Be(arCourseTitle);
            detail.EvaluatorName.Should().Be("Test Instructor");
            detail.OverallPercentage.Should().Be(70.00m);
            detail.Scores[0].CriterionName.Should().Be("Clarity");
            detail.Scores[1].CriterionName.Should().Be("فقط عربي");
        }
        finally
        {
            await db.SiteSettings
                .Where(s => s.Key == "EnforcePaymentBlock")
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Value, "false"));
        }
    }

    [Fact]
    public async Task StudentEvaluations_ConstantQueryCountAcross1Vs5Evaluations()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var (course, cohort, instUser, _, plan) =
            await EvaluationTestData.SeedCourseCohortInstructorAsync(db);
        var (rubric, criteria) = await EvaluationTestData.SeedRubricWithCriteriaAsync(db, course.Id, 2, 10m);

        var (st1, _) = await EvaluationTestData.SeedEnrolledStudentAsync(db, cohort.Id, plan.Id);
        var (st5, _) = await EvaluationTestData.SeedEnrolledStudentAsync(db, cohort.Id, plan.Id);

        await EvaluationTestData.SeedEvaluationAsync(
            db, cohort.Id, st1.Id, rubric.Id, instUser.Id.ToString(),
            new DateOnly(2026, 6, 1), [(criteria[0].Id, 8m, null), (criteria[1].Id, 8m, null)],
            isVisible: true);

        for (var i = 0; i < 5; i++)
        {
            await EvaluationTestData.SeedEvaluationAsync(
                db, cohort.Id, st5.Id, rubric.Id, instUser.Id.ToString(),
                new DateOnly(2026, 6, 1 + i), [(criteria[0].Id, 7m, null), (criteria[1].Id, 9m, null)],
                isVisible: true);
        }

        // Warm up caches
        AuthorizeAs(st1.Id, st1.Email!);
        (await _client.GetAsync("/api/v1/me/evaluations")).StatusCode.Should().Be(HttpStatusCode.OK);
        AuthorizeAs(st5.Id, st5.Email!);
        (await _client.GetAsync("/api/v1/me/evaluations")).StatusCode.Should().Be(HttpStatusCode.OK);

        var counter = new EfSqlCommandCounter();
        using var sub = DiagnosticListener.AllListeners.Subscribe(counter);

        counter.Reset();
        AuthorizeAs(st1.Id, st1.Email!);
        (await _client.GetAsync("/api/v1/me/evaluations")).StatusCode.Should().Be(HttpStatusCode.OK);
        var count1 = counter.Count;

        counter.Reset();
        AuthorizeAs(st5.Id, st5.Email!);
        var res5 = await _client.GetFromJsonAsync<PagedResult<StudentEvaluationListItemDto>>("/api/v1/me/evaluations");
        res5!.Items.Should().HaveCount(5);
        var count5 = counter.Count;

        count5.Should().Be(count1);
    }

    private sealed class EfSqlCommandCounter : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>
    {
        private int _count;
        public int Count => _count;
        public void Reset() => Interlocked.Exchange(ref _count, 0);

        public void OnNext(DiagnosticListener value)
        {
            if (value.Name == DbLoggerCategory.Name)
            {
                value.Subscribe(this);
            }
        }

        public void OnNext(KeyValuePair<string, object?> value)
        {
            if (value.Key == RelationalEventId.CommandExecuting.Name)
            {
                Interlocked.Increment(ref _count);
            }
        }

        public void OnError(Exception error) { }
        public void OnCompleted() { }
    }
}

using System.Diagnostics;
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
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Evaluations;

[Collection("IntegrationTests")]
public class EvaluationsEndToEndTests(CustomWebApplicationFactory factory)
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
    public async Task Lifecycle_AdminRubricCriteriaInstructorDraftPublishStudentListAndProgress()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var startDate = new DateOnly(2026, 6, 1);
        var (course, cohort, ownerInstructor, _, plan) =
            await EvaluationTestData.SeedCourseCohortInstructorAsync(db, startDate);
        var (otherInstructor, _) = await PortalTestData.CreateInstructorUserAsync(db);
        var (student, _) = await EvaluationTestData.SeedEnrolledStudentAsync(
            db, cohort.Id, plan.Id, EnrollmentStatus.Active, "Mona", "Saleh");

        var previousNow = _clock.UtcNowOffset;
        try
        {
            var t1 = new DateTimeOffset(2026, 6, 10, 10, 0, 0, TimeSpan.Zero);
            _clock.SetUtcNow(t1);

            // a) Admin creates a rubric + 2 bilingual criteria (ar + en)
            AuthorizeAs(Guid.NewGuid(), "admin@e.a", Roles.Admin, Permissions.RubricsManage);

            var rubricRes = await _client.PostAsJsonAsync(
                $"/api/v1/admin/courses/{course.Id}/rubrics",
                new CreateRubricRequest("Speaking Rubric", "Core speaking rubric", true));
            rubricRes.StatusCode.Should().Be(HttpStatusCode.Created);
            var rubric = await rubricRes.Content.ReadFromJsonAsync<RubricResponse>();

            var crit1Res = await _client.PostAsJsonAsync(
                $"/api/v1/admin/rubrics/{rubric!.Id}/criteria",
                new CreateCriterionRequest(10m, true, [
                    new CriterionTranslationDto("ar", "الطلاقة"),
                    new CriterionTranslationDto("en", "Fluency")
                ]));
            crit1Res.StatusCode.Should().Be(HttpStatusCode.Created);
            var crit1 = await crit1Res.Content.ReadFromJsonAsync<CriterionResponse>();

            var crit2Res = await _client.PostAsJsonAsync(
                $"/api/v1/admin/rubrics/{rubric.Id}/criteria",
                new CreateCriterionRequest(20m, true, [
                    new CriterionTranslationDto("ar", "النطق"),
                    new CriterionTranslationDto("en", "Pronunciation")
                ]));
            crit2Res.StatusCode.Should().Be(HttpStatusCode.Created);
            var crit2 = await crit2Res.Content.ReadFromJsonAsync<CriterionResponse>();

            // b) Owner instructor fetches cohort rubrics & students lookups
            AuthorizeAs(ownerInstructor.Id, ownerInstructor.Email!, Roles.Instructor, Permissions.EvaluationsManage);
            var rubricsLookup = await _client.GetFromJsonAsync<List<CohortRubricLookupDto>>(
                $"/api/v1/instructor/cohorts/{cohort.Id}/rubrics?lang=en");
            rubricsLookup.Should().NotBeNull();
            rubricsLookup!.Should().ContainSingle(r => r.Id == rubric.Id && r.Criteria.Count == 2);

            var studentsLookup = await _client.GetFromJsonAsync<List<CohortEvaluableStudentDto>>(
                $"/api/v1/instructor/cohorts/{cohort.Id}/students");
            studentsLookup.Should().NotBeNull();
            studentsLookup!.Should().ContainSingle(s => s.StudentId == student.Id);

            // c) Non-owner instructor tries to create an evaluation -> 403 Access.NotCohortInstructor
            AuthorizeAs(otherInstructor.Id, otherInstructor.Email!, Roles.Instructor, Permissions.EvaluationsManage);
            var forbiddenRes = await _client.PostAsJsonAsync(
                "/api/v1/instructor/evaluations",
                new CreateEvaluationRequest(
                    cohort.Id, student.Id, rubric.Id, new DateOnly(2026, 6, 5), "Blocked", false,
                    [new ScoreInputDto(crit1!.Id, 7m), new ScoreInputDto(crit2!.Id, 14m)]));
            forbiddenRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await forbiddenRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title
                .Should().Be("Access.NotCohortInstructor");

            // d) Owner creates Evaluation #1 as draft -> student sees 0 items and empty progress series
            AuthorizeAs(ownerInstructor.Id, ownerInstructor.Email!, Roles.Instructor, Permissions.EvaluationsManage);
            var eval1Res = await _client.PostAsJsonAsync(
                "/api/v1/instructor/evaluations",
                new CreateEvaluationRequest(
                    cohort.Id, student.Id, rubric.Id, new DateOnly(2026, 6, 5), "Draft 1", false,
                    [new ScoreInputDto(crit1.Id, 7m), new ScoreInputDto(crit2.Id, 14m)]));
            eval1Res.StatusCode.Should().Be(HttpStatusCode.Created);
            var eval1 = await eval1Res.Content.ReadFromJsonAsync<EvaluationDetailResponse>();
            eval1!.IsVisible.Should().BeFalse();
            eval1.PublishedAt.Should().BeNull();

            AuthorizeAs(student.Id, student.Email!, Roles.Student);
            var draftList = await _client.GetFromJsonAsync<PagedResult<StudentEvaluationListItemDto>>("/api/v1/me/evaluations");
            draftList!.TotalCount.Should().Be(0);
            var draftProg = await _client.GetFromJsonAsync<EvaluationProgressResponse>("/api/v1/me/evaluations/progress");
            draftProg!.Series.Should().BeEmpty();

            // e) Owner publishes Evaluation #1 via PUT -> PublishedAt set
            var tPublish = t1.AddHours(1);
            _clock.SetUtcNow(tPublish);
            AuthorizeAs(ownerInstructor.Id, ownerInstructor.Email!, Roles.Instructor, Permissions.EvaluationsManage);
            var pub1Res = await _client.PutAsJsonAsync(
                $"/api/v1/instructor/evaluations/{eval1.Id}",
                new UpdateEvaluationRequest(
                    new DateOnly(2026, 6, 5), "Published 1", true, eval1.RowVersion,
                    [new ScoreInputDto(crit1.Id, 7m), new ScoreInputDto(crit2.Id, 14m)]));
            pub1Res.StatusCode.Should().Be(HttpStatusCode.OK);
            var pub1 = await pub1Res.Content.ReadFromJsonAsync<EvaluationDetailResponse>();
            pub1!.IsVisible.Should().BeTrue();
            pub1.PublishedAt.Should().Be(tPublish);

            // f) Owner creates Evaluation #2 directly published on a later date
            var t2 = t1.AddDays(5);
            _clock.SetUtcNow(t2);
            var eval2Res = await _client.PostAsJsonAsync(
                "/api/v1/instructor/evaluations",
                new CreateEvaluationRequest(
                    cohort.Id, student.Id, rubric.Id, new DateOnly(2026, 6, 12), "Published 2", true,
                    [new ScoreInputDto(crit1.Id, 9m), new ScoreInputDto(crit2.Id, 18m)]));
            eval2Res.StatusCode.Should().Be(HttpStatusCode.Created);
            var eval2 = await eval2Res.Content.ReadFromJsonAsync<EvaluationDetailResponse>();
            eval2!.PublishedAt.Should().Be(t2);

            // Student list: 2 items newest first; Progress: 2 series with 2 points chronologically in ar & en
            AuthorizeAs(student.Id, student.Email!, Roles.Student);
            var visibleList = await _client.GetFromJsonAsync<PagedResult<StudentEvaluationListItemDto>>(
                "/api/v1/me/evaluations");
            visibleList!.TotalCount.Should().Be(2);
            visibleList.Items.Select(i => i.Id).Should().ContainInOrder(eval2.Id, eval1.Id);

            var progEn = await _client.GetFromJsonAsync<EvaluationProgressResponse>(
                "/api/v1/me/evaluations/progress?lang=en");
            progEn!.Series.Should().HaveCount(2);
            progEn.Series[0].CriterionName.Should().Be("Fluency");
            progEn.Series[0].DataPoints.Should().ContainInOrder(
                new ProgressPointDto(new DateOnly(2026, 6, 5), 7m),
                new ProgressPointDto(new DateOnly(2026, 6, 12), 9m));
            progEn.Series[1].CriterionName.Should().Be("Pronunciation");
            progEn.Series[1].DataPoints.Should().ContainInOrder(
                new ProgressPointDto(new DateOnly(2026, 6, 5), 14m),
                new ProgressPointDto(new DateOnly(2026, 6, 12), 18m));

            var progAr = await _client.GetFromJsonAsync<EvaluationProgressResponse>(
                "/api/v1/me/evaluations/progress?lang=ar");
            progAr!.Series[0].CriterionName.Should().Be("الطلاقة");
            progAr.Series[1].CriterionName.Should().Be("النطق");
        }
        finally
        {
            _clock.SetUtcNow(previousNow);
        }
    }

    [Fact]
    public async Task ConstantQueryCounts_InstructorListStudentListAndProgress()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        // Small cohort: 1 evaluation
        var (cSmall, cohSmall, instSmall, _, planSmall) =
            await EvaluationTestData.SeedCourseCohortInstructorAsync(db);
        var (rubSmall, critsSmall) = await EvaluationTestData.SeedRubricWithCriteriaAsync(db, cSmall.Id, 2, 10m);
        var (stSmall, _) = await EvaluationTestData.SeedEnrolledStudentAsync(db, cohSmall.Id, planSmall.Id);
        await EvaluationTestData.SeedEvaluationAsync(
            db, cohSmall.Id, stSmall.Id, rubSmall.Id, instSmall.Id.ToString(),
            new DateOnly(2026, 6, 1), [(critsSmall[0].Id, 8m, null), (critsSmall[1].Id, 9m, null)],
            isVisible: true);

        // Larger cohort: 5 evaluations (10 scores)
        var (cBig, cohBig, instBig, _, planBig) =
            await EvaluationTestData.SeedCourseCohortInstructorAsync(db);
        var (rubBig, critsBig) = await EvaluationTestData.SeedRubricWithCriteriaAsync(db, cBig.Id, 2, 10m);
        var (stBig, _) = await EvaluationTestData.SeedEnrolledStudentAsync(db, cohBig.Id, planBig.Id);
        for (var i = 0; i < 5; i++)
        {
            await EvaluationTestData.SeedEvaluationAsync(
                db, cohBig.Id, stBig.Id, rubBig.Id, instBig.Id.ToString(),
                new DateOnly(2026, 6, 1 + i), [(critsBig[0].Id, 7m, null), (critsBig[1].Id, 8m, null)],
                isVisible: true);
        }

        var counter = new EfSqlCommandCounter();
        using var sub = DiagnosticListener.AllListeners.Subscribe(counter);

        async Task<int> MeasureAsync(string url, Guid userId, string email, string role, params string[] perms)
        {
            AuthorizeAs(userId, email, role, perms);
            (await _client.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.OK);
            counter.Reset();
            (await _client.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.OK);
            return counter.Count;
        }

        var instCountSmall = await MeasureAsync(
            $"/api/v1/instructor/cohorts/{cohSmall.Id}/evaluations", instSmall.Id, instSmall.Email!, Roles.Instructor, Permissions.EvaluationsManage);
        var instCountBig = await MeasureAsync(
            $"/api/v1/instructor/cohorts/{cohBig.Id}/evaluations", instBig.Id, instBig.Email!, Roles.Instructor, Permissions.EvaluationsManage);
        instCountBig.Should().Be(instCountSmall);

        var meListSmall = await MeasureAsync("/api/v1/me/evaluations", stSmall.Id, stSmall.Email!, Roles.Student);
        var meListBig = await MeasureAsync("/api/v1/me/evaluations", stBig.Id, stBig.Email!, Roles.Student);
        meListBig.Should().Be(meListSmall);

        var progSmall = await MeasureAsync("/api/v1/me/evaluations/progress", stSmall.Id, stSmall.Email!, Roles.Student);
        var progBig = await MeasureAsync("/api/v1/me/evaluations/progress", stBig.Id, stBig.Email!, Roles.Student);
        progBig.Should().Be(progSmall);
    }

    [Fact]
    public async Task CleanDb_MigrationsApplyAndDoubleSeedingPreservesRevocations()
    {
        using var baseScope = _factory.Services.CreateScope();
        var baseDb = baseScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var builder = new SqlConnectionStringBuilder(baseDb.Database.GetConnectionString()!)
        {
            InitialCatalog = $"ElevenAcademy_M8Close_{Guid.NewGuid():N}"
        };

        using var ephemeralFactory = _factory.WithWebHostBuilder(webBuilder =>
            webBuilder.UseSetting("ConnectionStrings:Default", builder.ConnectionString));

        using var _ = ephemeralFactory.CreateClient();
        using var scope = ephemeralFactory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<ElevenDbContext>();

        try
        {
            await DbSeeder.SeedAsync(sp);

            var m8Codes = new[] { Permissions.RubricsManage, Permissions.EvaluationsManage };
            var m8Perms = await db.Permissions.Where(p => m8Codes.Contains(p.Code)).ToListAsync();
            m8Perms.Should().HaveCount(2);

            var adminRole = await db.Roles.FirstAsync(r => r.Name == Roles.Admin);
            var instructorRole = await db.Roles.FirstAsync(r => r.Name == Roles.Instructor);
            var rubricsPerm = m8Perms.Single(p => p.Code == Permissions.RubricsManage);
            var evalsPerm = m8Perms.Single(p => p.Code == Permissions.EvaluationsManage);

            // Revoke rubrics.manage from Admin and evaluations.manage from Instructor -> re-seed must NOT restore
            await db.RolePermissions
                .Where(rp => (rp.RoleId == adminRole.Id && rp.PermissionId == rubricsPerm.Id) ||
                             (rp.RoleId == instructorRole.Id && rp.PermissionId == evalsPerm.Id))
                .ExecuteDeleteAsync();

            await DbSeeder.SeedAsync(sp);

            (await db.RolePermissions.AnyAsync(
                rp => rp.RoleId == adminRole.Id && rp.PermissionId == rubricsPerm.Id)).Should().BeFalse();
            (await db.RolePermissions.AnyAsync(
                rp => rp.RoleId == instructorRole.Id && rp.PermissionId == evalsPerm.Id)).Should().BeFalse();
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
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

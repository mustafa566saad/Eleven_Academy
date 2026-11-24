using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Assignments.DTOs;
using Eleven.Application.Evaluations.DTOs;
using Eleven.Domain.Assignments;
using Eleven.Domain.Constants;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Domain.Notifications;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Notifications;

[Collection("IntegrationTests")]
public class EventTriggersTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory = factory;
    private readonly HttpClient _client = factory.CreateClient();
    private readonly IConfiguration _config = factory.Services.GetRequiredService<IConfiguration>();
    private readonly FakeDateTimeProvider _clock = factory.Services.GetRequiredService<FakeDateTimeProvider>();
    private readonly FakeEmailService _fakeEmail = factory.Services.GetRequiredService<FakeEmailService>();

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
    public async Task EvaluationPublished_AssignmentCreated_SubmissionGraded_DispatchNotificationsAndEmails()
    {
        var now = new DateTimeOffset(2026, 7, 1, 10, 0, 0, TimeSpan.Zero);
        _clock.SetUtcNow(now);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"evt_{Guid.NewGuid():N}", isPublished: true);
        var cohort1 = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"EV1_{Guid.NewGuid():N}");
        var cohort2 = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"EV2_{Guid.NewGuid():N}");
        cohort1.StartDate = new DateOnly(2026, 6, 1);
        cohort1.EndDate = new DateOnly(2026, 9, 1);
        cohort2.StartDate = new DateOnly(2026, 6, 1);
        cohort2.EndDate = new DateOnly(2026, 9, 1);

        var plan = new PricingPlan
        {
            Id = Guid.NewGuid(),
            CourseId = course.Id,
            Type = PricingPlanType.Full,
            Price = 1000m,
            InstallmentsCount = 1,
            IsActive = true
        };
        db.PricingPlans.Add(plan);

        var rubric = new EvaluationRubric
        {
            Id = Guid.NewGuid(),
            CourseId = course.Id,
            Name = "Midterm Rubric",
            IsActive = true
        };
        var criterion = new EvaluationCriterion
        {
            Id = Guid.NewGuid(),
            RubricId = rubric.Id,
            MaxScore = 10m,
            DisplayOrder = 1,
            IsActive = true,
            Translations =
            {
                new EvaluationCriterionTranslation { Id = Guid.NewGuid(), LanguageCode = "en", Name = "Quality" },
                new EvaluationCriterionTranslation { Id = Guid.NewGuid(), LanguageCode = "ar", Name = "الجودة" }
            }
        };
        db.EvaluationRubrics.Add(rubric);
        db.EvaluationCriteria.Add(criterion);
        await db.SaveChangesAsync();

        var stActive1 = await EnrollmentTestData.SeedStudentUserAsync(db, $"ev_a1_{Guid.NewGuid():N}@e.a");
        var stActive2 = await EnrollmentTestData.SeedStudentUserAsync(db, $"ev_a2_{Guid.NewGuid():N}@e.a");
        var stSuspended = await EnrollmentTestData.SeedStudentUserAsync(db, $"ev_sus_{Guid.NewGuid():N}@e.a");
        var stCancelled = await EnrollmentTestData.SeedStudentUserAsync(db, $"ev_can_{Guid.NewGuid():N}@e.a");
        var stOtherCohort = await EnrollmentTestData.SeedStudentUserAsync(db, $"ev_oth_{Guid.NewGuid():N}@e.a");

        await EnrollmentTestData.SeedEnrollmentAsync(db, stActive1.Id, cohort1.Id, plan.Id, EnrollmentStatus.Active);
        await EnrollmentTestData.SeedEnrollmentAsync(db, stActive2.Id, cohort1.Id, plan.Id, EnrollmentStatus.Active);
        await EnrollmentTestData.SeedEnrollmentAsync(db, stSuspended.Id, cohort1.Id, plan.Id, EnrollmentStatus.Suspended);
        await EnrollmentTestData.SeedEnrollmentAsync(db, stCancelled.Id, cohort1.Id, plan.Id, EnrollmentStatus.Cancelled);
        await EnrollmentTestData.SeedEnrollmentAsync(db, stOtherCohort.Id, cohort2.Id, plan.Id, EnrollmentStatus.Active);

        var (instUser, instructor) = await PortalTestData.CreateInstructorUserAsync(db, $"ev_inst_{Guid.NewGuid():N}@e.a");
        db.CourseInstructors.Add(new CourseInstructor { CourseId = course.Id, InstructorId = instructor.Id });
        await db.SaveChangesAsync();

        AuthorizeAs(
            instUser.Id,
            instUser.Email!,
            Roles.Instructor,
            Permissions.EvaluationsManage,
            Permissions.AssignmentsManage,
            Permissions.SubmissionsGrade);

        var evalDate = new DateOnly(2026, 7, 1);

        // 1. Draft evaluation -> NO notification, NO email
        _fakeEmail.Clear();
        var draftCreateRes = await _client.PostAsJsonAsync("/api/v1/instructor/evaluations", new CreateEvaluationRequest(
            cohort1.Id,
            stActive1.Id,
            rubric.Id,
            evalDate,
            "Draft comment",
            IsVisible: false,
            Scores: [new ScoreInputDto(criterion.Id, 8m)]));
        draftCreateRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var draftEval = await draftCreateRes.Content.ReadFromJsonAsync<EvaluationDetailResponse>();
        draftEval.Should().NotBeNull();

        (await db.Notifications.AsNoTracking()
            .CountAsync(n => n.RelatedEntityId == draftEval!.Id && n.Type == NotificationType.EvaluationPublished))
            .Should().Be(0);
        _fakeEmail.SentEmails.Should().BeEmpty();

        // 2. Publish draft via PUT -> 1 EvaluationPublished notification + 1 email
        _fakeEmail.Clear();
        var publishPutRes = await _client.PutAsJsonAsync($"/api/v1/instructor/evaluations/{draftEval!.Id}", new UpdateEvaluationRequest(
            evalDate,
            "Published comment",
            IsVisible: true,
            RowVersion: draftEval.RowVersion,
            Scores: [new ScoreInputDto(criterion.Id, 8.5m)]));
        publishPutRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var publishedEval = await publishPutRes.Content.ReadFromJsonAsync<EvaluationDetailResponse>();
        publishedEval.Should().NotBeNull();

        (await db.Notifications.AsNoTracking()
            .CountAsync(n => n.RelatedEntityId == draftEval.Id &&
                             n.UserId == stActive1.Id &&
                             n.Type == NotificationType.EvaluationPublished))
            .Should().Be(1);
        _fakeEmail.SentEmails.Should().ContainSingle(e => e.To == stActive1.Email);

        // 3. Edit already-published, hide, and re-publish -> NO second notification/email
        _fakeEmail.Clear();
        var editPubRes = await _client.PutAsJsonAsync($"/api/v1/instructor/evaluations/{draftEval.Id}", new UpdateEvaluationRequest(
            evalDate,
            "Edited published",
            IsVisible: true,
            RowVersion: publishedEval!.RowVersion,
            Scores: [new ScoreInputDto(criterion.Id, 9m)]));
        editPubRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var editedEval = await editPubRes.Content.ReadFromJsonAsync<EvaluationDetailResponse>();

        var hideRes = await _client.PutAsJsonAsync($"/api/v1/instructor/evaluations/{draftEval.Id}", new UpdateEvaluationRequest(
            evalDate,
            "Hidden",
            IsVisible: false,
            RowVersion: editedEval!.RowVersion,
            Scores: [new ScoreInputDto(criterion.Id, 9m)]));
        hideRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var hiddenEval = await hideRes.Content.ReadFromJsonAsync<EvaluationDetailResponse>();

        var republishRes = await _client.PutAsJsonAsync($"/api/v1/instructor/evaluations/{draftEval.Id}", new UpdateEvaluationRequest(
            evalDate,
            "Republished",
            IsVisible: true,
            RowVersion: hiddenEval!.RowVersion,
            Scores: [new ScoreInputDto(criterion.Id, 9m)]));
        republishRes.StatusCode.Should().Be(HttpStatusCode.OK);

        (await db.Notifications.AsNoTracking()
            .CountAsync(n => n.RelatedEntityId == draftEval.Id && n.Type == NotificationType.EvaluationPublished))
            .Should().Be(1);
        _fakeEmail.SentEmails.Should().BeEmpty();

        // 4. Directly published evaluation -> 1 EvaluationPublished notification + 1 email
        _fakeEmail.Clear();
        var directPubRes = await _client.PostAsJsonAsync("/api/v1/instructor/evaluations", new CreateEvaluationRequest(
            cohort1.Id,
            stActive2.Id,
            rubric.Id,
            evalDate,
            "Direct publish",
            IsVisible: true,
            Scores: [new ScoreInputDto(criterion.Id, 7m)]));
        directPubRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var directEval = await directPubRes.Content.ReadFromJsonAsync<EvaluationDetailResponse>();

        (await db.Notifications.AsNoTracking()
            .CountAsync(n => n.RelatedEntityId == directEval!.Id &&
                             n.UserId == stActive2.Id &&
                             n.Type == NotificationType.EvaluationPublished))
            .Should().Be(1);
        _fakeEmail.SentEmails.Should().ContainSingle(e => e.To == stActive2.Email);

        // 5. Creating an assignment -> notifies ONLY Active students in cohort1
        _fakeEmail.Clear();
        var createAssignRes = await _client.PostAsJsonAsync(
            $"/api/v1/instructor/cohorts/{cohort1.Id}/assignments",
            new
            {
                title = "Homework 1",
                description = "Solve exercises 1-5",
                dueDate = now.AddDays(5),
                maxScore = 100m,
                latePolicy = LatePolicy.Accept,
                penaltyPercentPerDay = 0m,
                maxPenaltyPercent = 0m,
                maxAttempts = (int?)null
            });
        createAssignRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var assignment = await createAssignRes.Content.ReadFromJsonAsync<AssignmentDetailDto>();
        assignment.Should().NotBeNull();

        var assignNotifs = await db.Notifications.AsNoTracking()
            .Where(n => n.RelatedEntityId == assignment!.Id && n.Type == NotificationType.AssignmentCreated)
            .Select(n => n.UserId)
            .ToListAsync();
        assignNotifs.Should().BeEquivalentTo(new[] { stActive1.Id, stActive2.Id });
        _fakeEmail.SentEmails.Select(e => e.To).Should().BeEquivalentTo(new[] { stActive1.Email!, stActive2.Email! });

        // 6. Grading a submission -> notifies submitting student with SubmissionGraded + email
        var submission = new Submission
        {
            Id = Guid.NewGuid(),
            AssignmentId = assignment!.Id,
            StudentId = stActive1.Id,
            AttemptNumber = 1,
            Status = SubmissionStatus.Submitted,
            ResponseText = "My answer",
            SubmittedAt = now.AddHours(1),
            CreatedAt = now.AddHours(1)
        };
        db.Submissions.Add(submission);
        await db.SaveChangesAsync();

        _fakeEmail.Clear();
        var gradeRes = await _client.PatchAsJsonAsync(
            $"/api/v1/instructor/submissions/{submission.Id}/grade",
            new { score = 92m, feedback = "Great work" });
        gradeRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var gradeNotifs = await db.Notifications.AsNoTracking()
            .Where(n => n.RelatedEntityId == submission.Id && n.Type == NotificationType.SubmissionGraded)
            .ToListAsync();
        gradeNotifs.Should().ContainSingle(n => n.UserId == stActive1.Id && n.Message.Contains("92"));
        _fakeEmail.SentEmails.Should().ContainSingle(e => e.To == stActive1.Email);
    }
}

using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.Controllers;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Me.Assignments.DTOs;
using Eleven.Application.Submissions.DTOs;
using Eleven.Domain.Assignments;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Catalog.Submissions;
using Eleven.Infrastructure.Identity;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Assignments;

[Collection("IntegrationTests")]
public class InstructorGradingIntegrationTests(CustomWebApplicationFactory factory)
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

    private static async Task<(Cohort Cohort, PricingPlan Plan, Guid InstructorUserId)> SeedCohortAndInstructorAsync(ElevenDbContext db)
    {
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"grd_c_{Guid.NewGuid():N}", isPublished: false);
        var cohort = await CatalogTestData.SeedCohortAsync(
            db, course.Id, code: $"GRD_{Guid.NewGuid():N}"[..14], status: CohortStatus.Open, capacity: 25);

        var plan = new PricingPlan
        {
            Id = Guid.NewGuid(),
            CourseId = course.Id,
            Name = $"Plan_{Guid.NewGuid():N}"[..16],
            Type = PricingPlanType.Full,
            Price = 1000m,
            InstallmentsCount = 1,
            IsActive = true
        };
        db.PricingPlans.Add(plan);
        await db.SaveChangesAsync();

        var (instUser, instructor) = await PortalTestData.CreateInstructorUserAsync(db);
        db.CourseInstructors.Add(new CourseInstructor
        {
            CourseId = course.Id,
            InstructorId = instructor.Id,
            DisplayOrder = 1,
            IsPrimary = true
        });
        await db.SaveChangesAsync();

        return (cohort, plan, instUser.Id);
    }

    [Fact]
    public async Task ListFiltersPaginationAndAttemptsFilter_WorkCorrectly()
    {
        Guid assignmentId;
        Guid instructorUserId;
        Guid student1Attempt1Id;
        Guid student1Attempt2Id;
        Guid student2Attempt1Id;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var (cohort, plan, instId) = await SeedCohortAndInstructorAsync(db);
            instructorUserId = instId;

            var due = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
            var assignment = await PortalTestData.SeedAssignmentAsync(db, cohort.Id, dueDate: due);
            assignmentId = assignment.Id;

            var (s1, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, cohort.Id, plan.Id);
            var (s2, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, cohort.Id, plan.Id);

            // Student 1: attempt 1 on-time ungraded, attempt 2 late graded
            var s1a1 = await PortalTestData.SeedSubmissionAsync(
                db, assignment.Id, s1.Id, attemptNumber: 1, status: SubmissionStatus.Submitted, submittedAt: due.AddHours(-2));
            s1a1.IsLate = false;
            var s1a2 = await PortalTestData.SeedSubmissionAsync(
                db, assignment.Id, s1.Id, attemptNumber: 2, status: SubmissionStatus.Graded, submittedAt: due.AddHours(10),
                score: 90m, penaltyPercent: 10m, finalScore: 81m, gradedAt: due.AddHours(12));
            s1a2.IsLate = true;

            // Student 2: attempt 1 on-time ungraded
            var s2a1 = await PortalTestData.SeedSubmissionAsync(
                db, assignment.Id, s2.Id, attemptNumber: 1, status: SubmissionStatus.Submitted, submittedAt: due.AddHours(-1));
            s2a1.IsLate = false;

            await db.SaveChangesAsync();

            student1Attempt1Id = s1a1.Id;
            student1Attempt2Id = s1a2.Id;
            student2Attempt1Id = s2a1.Id;
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.SubmissionsGrade));

        // 1. Default (attempts=latest): shows only latest attempt per student (2 items)
        var latestRes = await _client.GetAsync($"/api/v1/instructor/assignments/{assignmentId}/submissions");
        latestRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var latest = await latestRes.Content.ReadFromJsonAsync<PagedResult<InstructorSubmissionSummaryDto>>();
        latest!.TotalCount.Should().Be(2);
        latest.Items.Select(x => x.Id).Should().BeEquivalentTo([student1Attempt2Id, student2Attempt1Id]);
        latest.Items.Should().AllSatisfy(x => x.StudentDisplayName.Should().NotBeNullOrWhiteSpace());

        // 2. attempts=all: shows all 3 attempts
        var allRes = await _client.GetAsync($"/api/v1/instructor/assignments/{assignmentId}/submissions?attempts=all");
        allRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var all = await allRes.Content.ReadFromJsonAsync<PagedResult<InstructorSubmissionSummaryDto>>();
        all!.TotalCount.Should().Be(3);

        // 3. Filters graded=true & late=true
        var gradedLateRes = await _client.GetAsync($"/api/v1/instructor/assignments/{assignmentId}/submissions?graded=true&late=true");
        gradedLateRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var gradedLate = await gradedLateRes.Content.ReadFromJsonAsync<PagedResult<InstructorSubmissionSummaryDto>>();
        gradedLate!.Items.Should().ContainSingle(x => x.Id == student1Attempt2Id);

        // 4. Filter graded=false & late=false
        var ungradedOnTimeRes = await _client.GetAsync($"/api/v1/instructor/assignments/{assignmentId}/submissions?graded=false&late=false");
        ungradedOnTimeRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var ungradedOnTime = await ungradedOnTimeRes.Content.ReadFromJsonAsync<PagedResult<InstructorSubmissionSummaryDto>>();
        ungradedOnTime!.Items.Should().ContainSingle(x => x.Id == student2Attempt1Id);

        // 5. Pagination (pageSize=1)
        var page1 = await (await _client.GetAsync($"/api/v1/instructor/assignments/{assignmentId}/submissions?attempts=all&page=1&pageSize=1"))
            .Content.ReadFromJsonAsync<PagedResult<InstructorSubmissionSummaryDto>>();
        page1!.TotalCount.Should().Be(3);
        page1.Items.Should().HaveCount(1);

        // 6. Detail includes attemptNumber and earlier attempts
        var detailRes = await _client.GetAsync($"/api/v1/instructor/submissions/{student1Attempt2Id}");
        detailRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var detail = await detailRes.Content.ReadFromJsonAsync<InstructorSubmissionDetailDto>();
        detail!.AttemptNumber.Should().Be(2);
        detail.EarlierAttempts.Should().ContainSingle(a => a.Id == student1Attempt1Id && a.AttemptNumber == 1);

        // 7. Grading non-latest attempt returns 409 Grading.NotLatestAttempt (Correction T11)
        var oldGradeRes = await _client.PatchAsJsonAsync(
            $"/api/v1/instructor/submissions/{student1Attempt1Id}/grade",
            new GradeSubmissionRequest(80m, "Old attempt"));
        oldGradeRes.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await oldGradeRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Grading.NotLatestAttempt");
    }

    [Fact]
    public async Task Grading_OnTime_LateWithPenalty_CappedPenalty_Regrade_AndStudentSeesResult()
    {
        Guid instructorUserId;
        ApplicationUser studentOnTime;
        ApplicationUser studentLate;
        ApplicationUser studentVeryLate;
        Guid onTimeSubId;
        Guid lateSubId;
        Guid veryLateSubId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var (cohort, plan, instId) = await SeedCohortAndInstructorAsync(db);
            instructorUserId = instId;

            var due = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
            var assignment = await PortalTestData.SeedAssignmentAsync(
                db, cohort.Id, dueDate: due, maxScore: 100m,
                latePolicy: LatePolicy.AcceptWithPenalty, penaltyPercentPerDay: 10m, maxPenaltyPercent: 30m);

            (studentOnTime, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, cohort.Id, plan.Id);
            (studentLate, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, cohort.Id, plan.Id);
            (studentVeryLate, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, cohort.Id, plan.Id);

            // On-time submission
            onTimeSubId = (await PortalTestData.SeedSubmissionAsync(
                db, assignment.Id, studentOnTime.Id, submittedAt: due.AddHours(-1))).Id;

            // Late submission: T + 1.5 days -> ceil(1.5) = 2 days * 10% = 20%, raw 80 -> 64.00
            var lateSub = await PortalTestData.SeedSubmissionAsync(
                db, assignment.Id, studentLate.Id, submittedAt: due.AddHours(36));
            lateSub.IsLate = true;
            lateSubId = lateSub.Id;

            // Very late submission: T + 10 days -> capped at MaxPenaltyPercent = 30%, raw 100 -> 70.00
            var veryLateSub = await PortalTestData.SeedSubmissionAsync(
                db, assignment.Id, studentVeryLate.Id, submittedAt: due.AddDays(10));
            veryLateSub.IsLate = true;
            veryLateSubId = veryLateSub.Id;

            await db.SaveChangesAsync();
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.SubmissionsGrade));

        // 1. On-time grading -> 0% penalty
        var onTimeRes = await _client.PatchAsJsonAsync(
            $"/api/v1/instructor/submissions/{onTimeSubId}/grade",
            new GradeSubmissionRequest(92m, "Solid work"));
        onTimeRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var onTimeDto = await onTimeRes.Content.ReadFromJsonAsync<InstructorSubmissionDetailDto>();
        onTimeDto!.Score.Should().Be(92m);
        onTimeDto.PenaltyPercent.Should().Be(0m);
        onTimeDto.FinalScore.Should().Be(92m);
        onTimeDto.Feedback.Should().Be("Solid work");
        onTimeDto.GradedAt.Should().NotBeNull();
        onTimeDto.GradedBy.Should().Be(instructorUserId.ToString());

        // 2. Late T + 1.5 days, 10%/day, raw 80 -> 20% penalty, 64.00 final
        var lateRes = await _client.PatchAsJsonAsync(
            $"/api/v1/instructor/submissions/{lateSubId}/grade",
            new GradeSubmissionRequest(80m, "Submitted 1.5 days late"));
        lateRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var lateDto = await lateRes.Content.ReadFromJsonAsync<InstructorSubmissionDetailDto>();
        lateDto!.Score.Should().Be(80m);
        lateDto.PenaltyPercent.Should().Be(20m);
        lateDto.FinalScore.Should().Be(64.00m);

        // 3. Very late T + 10 days -> capped at 30%, raw 100 -> 70.00
        var cappedRes = await _client.PatchAsJsonAsync(
            $"/api/v1/instructor/submissions/{veryLateSubId}/grade",
            new GradeSubmissionRequest(100m, "Capped penalty"));
        cappedRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var cappedDto = await cappedRes.Content.ReadFromJsonAsync<InstructorSubmissionDetailDto>();
        cappedDto!.PenaltyPercent.Should().Be(30m);
        cappedDto.FinalScore.Should().Be(70.00m);

        // 4. Re-grading overwrites score, finalScore and feedback
        var regradeRes = await _client.PatchAsJsonAsync(
            $"/api/v1/instructor/submissions/{lateSubId}/grade",
            new GradeSubmissionRequest(90m, "Re-evaluated after review"));
        regradeRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var regraded = await regradeRes.Content.ReadFromJsonAsync<InstructorSubmissionDetailDto>();
        regraded!.Score.Should().Be(90m);
        regraded.PenaltyPercent.Should().Be(20m);
        regraded.FinalScore.Should().Be(72.00m);
        regraded.Feedback.Should().Be("Re-evaluated after review");

        // 5. Student endpoint from T9 now shows the score, penalty, finalScore and feedback
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(studentLate.Id, studentLate.Email!, Roles.Student));
        var studentRes = await _client.GetAsync($"/api/v1/me/submissions/{lateSubId}");
        studentRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var studentDto = await studentRes.Content.ReadFromJsonAsync<StudentSubmissionDetailDto>();
        studentDto!.Status.Should().Be(SubmissionStatus.Graded);
        studentDto.Score.Should().Be(90m);
        studentDto.PenaltyPercent.Should().Be(20m);
        studentDto.FinalScore.Should().Be(72.00m);
        studentDto.Feedback.Should().Be("Re-evaluated after review");
    }

    [Fact]
    public async Task InvalidScore_Returns400FieldErrorOnScore()
    {
        Guid instructorUserId;
        Guid submissionId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var (cohort, plan, instId) = await SeedCohortAndInstructorAsync(db);
            instructorUserId = instId;

            var assignment = await PortalTestData.SeedAssignmentAsync(db, cohort.Id, maxScore: 50m);
            var (student, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, cohort.Id, plan.Id);
            submissionId = (await PortalTestData.SeedSubmissionAsync(db, assignment.Id, student.Id)).Id;
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.SubmissionsGrade));

        // 1. Score > MaxScore (55 > 50)
        var overRes = await _client.PatchAsJsonAsync(
            $"/api/v1/instructor/submissions/{submissionId}/grade",
            new GradeSubmissionRequest(55m));
        overRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await overRes.Content.ReadFromJsonAsync<ValidationProblemDetails>())!.Errors.Should().ContainKey("Score");

        // 2. Negative score
        var negRes = await _client.PatchAsJsonAsync(
            $"/api/v1/instructor/submissions/{submissionId}/grade",
            new GradeSubmissionRequest(-1m));
        negRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await negRes.Content.ReadFromJsonAsync<ValidationProblemDetails>())!.Errors.Should().ContainKey("Score");

        // 3. More than 2 decimal places
        var precRes = await _client.PatchAsJsonAsync(
            $"/api/v1/instructor/submissions/{submissionId}/grade",
            new GradeSubmissionRequest(10.123m));
        precRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await precRes.Content.ReadFromJsonAsync<ValidationProblemDetails>())!.Errors.Should().ContainKey("Score");
    }

    [Fact]
    public async Task Authorization_OtherInstructor403_Student403_Anon401()
    {
        Guid assignmentId;
        Guid submissionId;
        Guid otherInstructorId;
        Guid studentId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var (cohort, plan, _) = await SeedCohortAndInstructorAsync(db);
            var assignment = await PortalTestData.SeedAssignmentAsync(db, cohort.Id);
            assignmentId = assignment.Id;

            var (student, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, cohort.Id, plan.Id);
            studentId = student.Id;
            submissionId = (await PortalTestData.SeedSubmissionAsync(db, assignment.Id, student.Id)).Id;

            var (otherInst, _) = await PortalTestData.CreateInstructorUserAsync(db);
            otherInstructorId = otherInst.Id;
        }

        // Anonymous -> 401
        _client.DefaultRequestHeaders.Authorization = null;
        (await _client.GetAsync($"/api/v1/instructor/assignments/{assignmentId}/submissions")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await _client.PatchAsJsonAsync($"/api/v1/instructor/submissions/{submissionId}/grade", new GradeSubmissionRequest(50m)))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // Student -> 403
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", BuildJwt(studentId, "stu@eleven.academy", Roles.Student));
        (await _client.GetAsync($"/api/v1/instructor/assignments/{assignmentId}/submissions")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await _client.PatchAsJsonAsync($"/api/v1/instructor/submissions/{submissionId}/grade", new GradeSubmissionRequest(50m)))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Another instructor -> 403 Access.NotCohortInstructor
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(otherInstructorId, "other@eleven.academy", Roles.Instructor, Permissions.SubmissionsGrade));
        var listBlocked = await _client.GetAsync($"/api/v1/instructor/assignments/{assignmentId}/submissions");
        listBlocked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await listBlocked.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Access.NotCohortInstructor");

        var detailBlocked = await _client.GetAsync($"/api/v1/instructor/submissions/{submissionId}");
        detailBlocked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await detailBlocked.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Access.NotCohortInstructor");

        var gradeBlocked = await _client.PatchAsJsonAsync(
            $"/api/v1/instructor/submissions/{submissionId}/grade",
            new GradeSubmissionRequest(50m));
        gradeBlocked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await gradeBlocked.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Access.NotCohortInstructor");
    }

    [Fact]
    public async Task ConcurrentGrading_RowVersionConflict_Returns409()
    {
        Guid submissionId;
        Guid instructorUserId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var (cohort, plan, instId) = await SeedCohortAndInstructorAsync(db);
            instructorUserId = instId;

            var assignment = await PortalTestData.SeedAssignmentAsync(db, cohort.Id);
            var (student, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, cohort.Id, plan.Id);
            submissionId = (await PortalTestData.SeedSubmissionAsync(db, assignment.Id, student.Id)).Id;
        }

        var barrier = new Barrier(2);

        async Task<Result<InstructorSubmissionDetailDto>> RunConcurrentGradeAsync(decimal score)
        {
            using var scope = _factory.Services.CreateScope();
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<ElevenDbContext>();

            var svc = new GradingService(
                db,
                new BarrierOwnershipService(barrier),
                sp.GetRequiredService<IDateTimeProvider>(),
                new FixedInstructorUser(instructorUserId),
                NullLogger<GradingService>.Instance);

            return await svc.GradeAsync(submissionId, score, $"Score {score}");
        }

        var results = await Task.WhenAll(
            RunConcurrentGradeAsync(85m),
            RunConcurrentGradeAsync(90m));

        results.Count(r => r.IsSuccess).Should().Be(1);
        var conflict = results.Single(r => r.IsFailure);
        conflict.Error.Code.Should().Be("Grading.ConcurrencyConflict");
        conflict.Error.Type.Should().Be(ErrorType.Conflict);
    }

    private sealed class BarrierOwnershipService(Barrier barrier) : IInstructorOwnershipService
    {
        private int _entered;

        public Task<bool> IsInstructorOfCohortAsync(Guid userId, Guid cohortId, CancellationToken ct = default) =>
            Task.FromResult(true);

        public Task<Result> EnsureCanManageCohortAsync(Guid cohortId, CancellationToken ct = default)
        {
            // Only pause on the first call (inside GradeAsync after loading the tracked Submission with RowVersion),
            // not on the follow-up GetByIdAsync call after SaveChanges succeeds.
            if (Interlocked.Increment(ref _entered) <= 2)
            {
                barrier.SignalAndWait(TimeSpan.FromSeconds(10));
            }

            return Task.FromResult(Result.Success());
        }
    }

    private sealed class FixedInstructorUser(Guid userId) : ICurrentUserService
    {
        public Guid? UserId => userId;
        public string? Email => "inst@eleven.academy";
        public bool IsAuthenticated => true;
        public IReadOnlyList<string> Roles => [Domain.Constants.Roles.Instructor];
        public IReadOnlyList<string> Permissions => [Domain.Constants.Permissions.SubmissionsGrade];
        public bool HasPermission(string permission) => permission == Domain.Constants.Permissions.SubmissionsGrade;
    }
}

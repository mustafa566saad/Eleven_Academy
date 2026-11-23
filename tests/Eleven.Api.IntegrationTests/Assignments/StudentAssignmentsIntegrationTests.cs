using System.Diagnostics;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Me.Assignments.DTOs;
using Eleven.Domain.Assignments;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Identity;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Assignments;

[Collection("IntegrationTests")]
public class StudentAssignmentsIntegrationTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory = factory;
    private readonly HttpClient _client = factory.CreateClient();
    private readonly IConfiguration _config = factory.Services.GetRequiredService<IConfiguration>();

    private string BuildJwt(Guid userId, string email, string role)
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

        var token = new JwtSecurityToken(
            issuer: jwt["Issuer"],
            audience: jwt["Audience"],
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private async Task SetEnforcePaymentBlockAsync(bool enabled)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var setting = await db.SiteSettings.FirstOrDefaultAsync(s => s.Key == "EnforcePaymentBlock");
        if (setting is null)
        {
            db.SiteSettings.Add(new SiteSetting
            {
                Id = Guid.NewGuid(),
                Key = "EnforcePaymentBlock",
                Value = enabled ? "true" : "false",
                ValueType = "Boolean",
                IsPublic = false,
                Description = "Enforce overdue payment block"
            });
        }
        else
        {
            setting.Value = enabled ? "true" : "false";
        }

        await db.SaveChangesAsync();
    }

    private static async Task<(Cohort Cohort, PricingPlan Plan)> SeedCohortAndPlanAsync(ElevenDbContext db)
    {
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"me_asg_{Guid.NewGuid():N}", isPublished: false);
        var cohort = await CatalogTestData.SeedCohortAsync(
            db, course.Id, code: $"MASG_{Guid.NewGuid():N}"[..14], status: CohortStatus.Open, capacity: 25);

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

        return (cohort, plan);
    }

    [Fact]
    public async Task CohortAssignmentsList_ShapeOrderingAndLatestAttemptSummary_Correct()
    {
        Guid cohortId;
        ApplicationUser student;
        Guid assignSoonId;
        Guid assignLaterId;
        Guid assignUnsubmittedId;
        Guid attempt2Id;

        using (var scope = _factory.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<ElevenDbContext>();
            var now = sp.GetRequiredService<FakeDateTimeProvider>().UtcNowOffset;

            var (cohort, plan) = await SeedCohortAndPlanAsync(db);
            cohortId = cohort.Id;
            (student, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, cohort.Id, plan.Id);

            var assignLater = await PortalTestData.SeedAssignmentAsync(
                db, cohort.Id, title: "Later", dueDate: now.AddDays(10), maxScore: 50m,
                latePolicy: LatePolicy.AcceptWithPenalty, penaltyPercentPerDay: 5m, maxPenaltyPercent: 25m, maxAttempts: 3);
            var assignSoon = await PortalTestData.SeedAssignmentAsync(
                db, cohort.Id, title: "Soonest", dueDate: now.AddDays(2), maxScore: 100m,
                latePolicy: LatePolicy.Reject, penaltyPercentPerDay: 0m, maxPenaltyPercent: 0m, maxAttempts: 2);
            var assignUnsubmitted = await PortalTestData.SeedAssignmentAsync(
                db, cohort.Id, title: "Middle", dueDate: now.AddDays(5));

            assignSoonId = assignSoon.Id;
            assignLaterId = assignLater.Id;
            assignUnsubmittedId = assignUnsubmitted.Id;

            await PortalTestData.SeedAssignmentAttachmentAsync(
                db, assignSoon.Id, fileKey: $"private/assignments/{assignSoon.Id}/a_{Guid.NewGuid():N}.pdf", originalFileName: "brief.pdf");

            // Two attempts on assignSoon: attempt 1 submitted, attempt 2 graded (latest counts, locks resubmission)
            await PortalTestData.SeedSubmissionAsync(
                db, assignSoon.Id, student.Id, attemptNumber: 1, status: SubmissionStatus.Submitted);
            var sub2 = await PortalTestData.SeedSubmissionAsync(
                db, assignSoon.Id, student.Id, attemptNumber: 2, status: SubmissionStatus.Graded,
                score: 90m, penaltyPercent: 10m, finalScore: 81m, feedback: "Well done", gradedAt: now);
            attempt2Id = sub2.Id;

            // 1 submitted attempt (not graded yet) on assignLater (maxAttempts 3 -> canResubmit true)
            await PortalTestData.SeedSubmissionAsync(
                db, assignLater.Id, student.Id, attemptNumber: 1, status: SubmissionStatus.Submitted,
                score: 77m, finalScore: 77m); // pre-populated numbers must stay hidden while Status != Graded
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(student.Id, student.Email!, Roles.Student));

        var res = await _client.GetAsync($"/api/v1/me/cohorts/{cohortId}/assignments");
        res.StatusCode.Should().Be(HttpStatusCode.OK);

        var paged = await res.Content.ReadFromJsonAsync<PagedResult<StudentAssignmentDto>>();
        paged.Should().NotBeNull();
        paged!.TotalCount.Should().Be(3);

        // Soonest due date first
        paged.Items.Select(a => a.Id).Should().ContainInOrder(assignSoonId, assignUnsubmittedId, assignLaterId);

        var soonDto = paged.Items[0];
        soonDto.Attachments.Should().ContainSingle(att => att.FileUrl.StartsWith("/api/v1/files/private/assignments/"));
        soonDto.MySubmission.Should().NotBeNull();
        soonDto.MySubmission!.Id.Should().Be(attempt2Id);
        soonDto.MySubmission.AttemptNumber.Should().Be(2);
        soonDto.MySubmission.Status.Should().Be(SubmissionStatus.Graded);
        soonDto.MySubmission.FinalScore.Should().Be(81m);
        soonDto.MySubmission.AttemptsUsed.Should().Be(2);
        soonDto.MySubmission.MaxAttempts.Should().Be(2);
        soonDto.MySubmission.CanResubmit.Should().BeFalse();

        var unsubDto = paged.Items[1];
        unsubDto.MySubmission.Should().BeNull();

        var laterDto = paged.Items[2];
        laterDto.LatePolicy.Policy.Should().Be(LatePolicy.AcceptWithPenalty);
        laterDto.LatePolicy.PenaltyPercentPerDay.Should().Be(5m);
        laterDto.MySubmission.Should().NotBeNull();
        laterDto.MySubmission!.Status.Should().Be(SubmissionStatus.Submitted);
        laterDto.MySubmission.FinalScore.Should().BeNull();
        laterDto.MySubmission.AttemptsUsed.Should().Be(1);
        laterDto.MySubmission.MaxAttempts.Should().Be(3);
        laterDto.MySubmission.CanResubmit.Should().BeTrue();
    }

    [Fact]
    public async Task SubmissionDetailAndHistory_GradeHiddenBeforeGrading_VisibleAfterGrading()
    {
        ApplicationUser student;
        Guid assignmentId;
        Guid ungradedSubmissionId;
        Guid gradedSubmissionId;

        using (var scope = _factory.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<ElevenDbContext>();
            var now = sp.GetRequiredService<FakeDateTimeProvider>().UtcNowOffset;

            var (cohort, plan) = await SeedCohortAndPlanAsync(db);
            (student, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, cohort.Id, plan.Id);

            var assignment = await PortalTestData.SeedAssignmentAsync(db, cohort.Id, maxAttempts: 5);
            assignmentId = assignment.Id;

            var ungraded = await PortalTestData.SeedSubmissionAsync(
                db, assignment.Id, student.Id, attemptNumber: 1, status: SubmissionStatus.Submitted,
                score: 50m, penaltyPercent: 10m, finalScore: 45m, feedback: "Secret draft", gradedAt: now);
            ungradedSubmissionId = ungraded.Id;

            await PortalTestData.SeedSubmissionAttachmentAsync(
                db, ungraded.Id, fileKey: $"private/submissions/{ungraded.Id}/draft_{Guid.NewGuid():N}.pdf", originalFileName: "draft.pdf");

            var graded = await PortalTestData.SeedSubmissionAsync(
                db, assignment.Id, student.Id, attemptNumber: 2, status: SubmissionStatus.Graded,
                score: 95m, penaltyPercent: 5m, finalScore: 90.25m, feedback: "Great work", gradedAt: now);
            gradedSubmissionId = graded.Id;

            await PortalTestData.SeedSubmissionAttachmentAsync(
                db, graded.Id, fileKey: $"private/submissions/{graded.Id}/final_{Guid.NewGuid():N}.pdf", originalFileName: "final.pdf");
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(student.Id, student.Email!, Roles.Student));

        // 1. Ungraded detail hides all grading fields
        var ungradedRes = await _client.GetAsync($"/api/v1/me/submissions/{ungradedSubmissionId}");
        ungradedRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var ungradedDto = await ungradedRes.Content.ReadFromJsonAsync<StudentSubmissionDetailDto>();
        ungradedDto!.Score.Should().BeNull();
        ungradedDto.PenaltyPercent.Should().BeNull();
        ungradedDto.FinalScore.Should().BeNull();
        ungradedDto.Feedback.Should().BeNull();
        ungradedDto.GradedAt.Should().BeNull();
        ungradedDto.Attachments.Should().ContainSingle(a => a.FileUrl.StartsWith("/api/v1/files/private/submissions/"));

        // 2. Graded detail exposes all grading fields
        var gradedRes = await _client.GetAsync($"/api/v1/me/submissions/{gradedSubmissionId}");
        gradedRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var gradedDto = await gradedRes.Content.ReadFromJsonAsync<StudentSubmissionDetailDto>();
        gradedDto!.Score.Should().Be(95m);
        gradedDto.PenaltyPercent.Should().Be(5m);
        gradedDto.FinalScore.Should().Be(90.25m);
        gradedDto.Feedback.Should().Be("Great work");
        gradedDto.GradedAt.Should().NotBeNull();

        // 3. History endpoint (MeSubmissionHistoryController) returns own attempts newest first
        var historyRes = await _client.GetAsync($"/api/v1/me/assignments/{assignmentId}/submissions");
        historyRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var history = await historyRes.Content.ReadFromJsonAsync<List<StudentSubmissionDetailDto>>();
        history.Should().NotBeNull();
        history!.Select(h => h.AttemptNumber).Should().ContainInOrder(2, 1);
        history[0].FinalScore.Should().Be(90.25m);
        history[1].FinalScore.Should().BeNull();
    }

    [Fact]
    public async Task AnotherStudentsSubmission_Returns404()
    {
        ApplicationUser ownerStudent;
        ApplicationUser otherStudent;
        Guid submissionId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var (cohort, plan) = await SeedCohortAndPlanAsync(db);
            (ownerStudent, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, cohort.Id, plan.Id);
            (otherStudent, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, cohort.Id, plan.Id);

            var assignment = await PortalTestData.SeedAssignmentAsync(db, cohort.Id);
            var sub = await PortalTestData.SeedSubmissionAsync(db, assignment.Id, ownerStudent.Id);
            submissionId = sub.Id;
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(otherStudent.Id, otherStudent.Email!, Roles.Student));

        var res = await _client.GetAsync($"/api/v1/me/submissions/{submissionId}");
        res.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AccessControl_OverdueOn403_OverdueOff200_NotEnrolled403_Anon401()
    {
        Guid cohortId;
        Guid assignmentId;
        Guid submissionId;
        ApplicationUser overdueStudent;
        ApplicationUser outsider;

        using (var scope = _factory.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<ElevenDbContext>();
            var fakeClock = sp.GetRequiredService<FakeDateTimeProvider>();

            var (cohort, plan) = await SeedCohortAndPlanAsync(db);
            cohortId = cohort.Id;
            var assignment = await PortalTestData.SeedAssignmentAsync(db, cohort.Id);
            assignmentId = assignment.Id;

            overdueStudent = await EnrollmentTestData.SeedStudentUserAsync(db, $"ov_{Guid.NewGuid():N}@eleven.academy");
            var stuRole = await db.Roles.FirstAsync(r => r.Name == Roles.Student);
            db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = overdueStudent.Id, RoleId = stuRole.Id });
            await db.SaveChangesAsync();

            var enrollment = await EnrollmentTestData.SeedEnrollmentAsync(
                db, overdueStudent.Id, cohort.Id, plan.Id, EnrollmentStatus.Active);
            await EnrollmentTestData.SeedInstallmentAsync(
                db, enrollment.Id, sequence: 1,
                dueDate: DateOnly.FromDateTime(fakeClock.UtcNow).AddDays(-10),
                amount: 1000m, paidAmount: 0m, status: InstallmentStatus.Pending);

            var sub = await PortalTestData.SeedSubmissionAsync(db, assignment.Id, overdueStudent.Id);
            submissionId = sub.Id;

            outsider = await EnrollmentTestData.SeedStudentUserAsync(db, $"out_{Guid.NewGuid():N}@eleven.academy");
        }

        // 1. Anonymous -> 401
        _client.DefaultRequestHeaders.Authorization = null;
        (await _client.GetAsync($"/api/v1/me/cohorts/{cohortId}/assignments")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await _client.GetAsync($"/api/v1/me/assignments/{assignmentId}/submissions")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await _client.GetAsync($"/api/v1/me/submissions/{submissionId}")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // 2. Not enrolled -> 403 Access.NotEnrolled
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(outsider.Id, outsider.Email!, Roles.Student));
        var notEnrolledList = await _client.GetAsync($"/api/v1/me/cohorts/{cohortId}/assignments");
        notEnrolledList.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await notEnrolledList.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Access.NotEnrolled");

        var notEnrolledHistory = await _client.GetAsync($"/api/v1/me/assignments/{assignmentId}/submissions");
        notEnrolledHistory.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await notEnrolledHistory.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Access.NotEnrolled");

        // 3. Overdue with EnforcePaymentBlock OFF (Correction C2) -> 200 across all 3 endpoints
        await SetEnforcePaymentBlockAsync(false);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(overdueStudent.Id, overdueStudent.Email!, Roles.Student));
        (await _client.GetAsync($"/api/v1/me/cohorts/{cohortId}/assignments")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await _client.GetAsync($"/api/v1/me/assignments/{assignmentId}/submissions")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await _client.GetAsync($"/api/v1/me/submissions/{submissionId}")).StatusCode.Should().Be(HttpStatusCode.OK);

        // 4. Overdue beyond grace with EnforcePaymentBlock ON -> 403 Access.PaymentOverdue
        await SetEnforcePaymentBlockAsync(true);
        try
        {
            var ovList = await _client.GetAsync($"/api/v1/me/cohorts/{cohortId}/assignments");
            ovList.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await ovList.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Access.PaymentOverdue");

            var ovHistory = await _client.GetAsync($"/api/v1/me/assignments/{assignmentId}/submissions");
            ovHistory.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await ovHistory.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Access.PaymentOverdue");

            var ovDetail = await _client.GetAsync($"/api/v1/me/submissions/{submissionId}");
            ovDetail.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await ovDetail.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Access.PaymentOverdue");
        }
        finally
        {
            await SetEnforcePaymentBlockAsync(false);
        }
    }

    [Fact]
    public async Task CohortAssignmentsList_NoN1_QueryCountDoesNotGrowWithNumberOfAssignments()
    {
        Guid cohort1Id;
        Guid cohort5Id;
        ApplicationUser student1;
        ApplicationUser student5;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

            var (cohort1, plan1) = await SeedCohortAndPlanAsync(db);
            cohort1Id = cohort1.Id;
            (student1, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, cohort1.Id, plan1.Id);
            var a1 = await PortalTestData.SeedAssignmentAsync(db, cohort1.Id, title: "A1");
            await PortalTestData.SeedAssignmentAttachmentAsync(db, a1.Id, fileKey: $"private/assignments/{a1.Id}/{Guid.NewGuid():N}.pdf");
            await PortalTestData.SeedSubmissionAsync(db, a1.Id, student1.Id);

            var (cohort5, plan5) = await SeedCohortAndPlanAsync(db);
            cohort5Id = cohort5.Id;
            (student5, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, cohort5.Id, plan5.Id);
            for (var i = 1; i <= 5; i++)
            {
                var a = await PortalTestData.SeedAssignmentAsync(db, cohort5.Id, title: $"A{i}");
                await PortalTestData.SeedAssignmentAttachmentAsync(db, a.Id, fileKey: $"private/assignments/{a.Id}/{Guid.NewGuid():N}.pdf");
                await PortalTestData.SeedSubmissionAsync(db, a.Id, student5.Id, attemptNumber: 1);
                await PortalTestData.SeedSubmissionAsync(db, a.Id, student5.Id, attemptNumber: 2);
            }
        }

        // Warm up caches (JWT active check, GraceDays, EnforcePaymentBlock)
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", BuildJwt(student1.Id, student1.Email!, Roles.Student));
        (await _client.GetAsync($"/api/v1/me/cohorts/{cohort1Id}/assignments")).StatusCode.Should().Be(HttpStatusCode.OK);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", BuildJwt(student5.Id, student5.Email!, Roles.Student));
        (await _client.GetAsync($"/api/v1/me/cohorts/{cohort5Id}/assignments")).StatusCode.Should().Be(HttpStatusCode.OK);

        var counter = new EfSqlCommandCounter();
        using var sub = DiagnosticListener.AllListeners.Subscribe(counter);

        // Measure 1 assignment
        counter.Reset();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", BuildJwt(student1.Id, student1.Email!, Roles.Student));
        var res1 = await _client.GetAsync($"/api/v1/me/cohorts/{cohort1Id}/assignments?pageSize=20");
        res1.StatusCode.Should().Be(HttpStatusCode.OK);
        var count1 = counter.Count;

        // Measure 5 assignments (10 submissions + 5 attachments)
        counter.Reset();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", BuildJwt(student5.Id, student5.Email!, Roles.Student));
        var res5 = await _client.GetAsync($"/api/v1/me/cohorts/{cohort5Id}/assignments?pageSize=20");
        res5.StatusCode.Should().Be(HttpStatusCode.OK);
        var page5 = await res5.Content.ReadFromJsonAsync<PagedResult<StudentAssignmentDto>>();
        page5!.Items.Should().HaveCount(5);
        var count5 = counter.Count;

        count5.Should().Be(count1, because: "query count must stay constant regardless of assignment count");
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

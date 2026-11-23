using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.Controllers;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Assignments.DTOs;
using Eleven.Domain.Assignments;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Assignments;

[Collection("IntegrationTests")]
public class InstructorAssignmentsIntegrationTests(CustomWebApplicationFactory factory)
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

    private async Task<(Guid CohortId, Guid InstructorUserId)> SeedCohortWithAssignedInstructorAsync(ElevenDbContext db)
    {
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"asg_c_{Guid.NewGuid():N}", isPublished: false);
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"ASGC_{Guid.NewGuid():N}"[..14]);
        var (user, instructor) = await PortalTestData.CreateInstructorUserAsync(db);

        db.CourseInstructors.Add(new CourseInstructor
        {
            CourseId = course.Id,
            InstructorId = instructor.Id,
            DisplayOrder = 1,
            IsPrimary = true
        });
        await db.SaveChangesAsync();

        return (cohort.Id, user.Id);
    }

    [Fact]
    public async Task CrudAndFilterAndDetailAttachments_HappyPath()
    {
        Guid cohortId;
        Guid instructorUserId;
        DateTimeOffset now;

        using (var scope = _factory.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<ElevenDbContext>();
            var clock = sp.GetRequiredService<FakeDateTimeProvider>();
            now = clock.UtcNowOffset;
            (cohortId, instructorUserId) = await SeedCohortWithAssignedInstructorAsync(db);
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.AssignmentsManage));

        // 1. Create omitting LatePolicy (defaults to Accept) and MaxAttempts (null = unlimited)
        var createRes1 = await _client.PostAsJsonAsync(
            $"/api/v1/instructor/cohorts/{cohortId}/assignments",
            new
            {
                Title = "Homework 1",
                Description = "Solve exercises 1-5",
                DueDate = now.AddDays(5)
            });
        createRes1.StatusCode.Should().Be(HttpStatusCode.Created);
        var created1 = await createRes1.Content.ReadFromJsonAsync<AssignmentDetailDto>();
        created1.Should().NotBeNull();
        created1!.LatePolicy.Should().Be(LatePolicy.Accept);
        created1.MaxScore.Should().Be(100m);
        created1.MaxAttempts.Should().BeNull();

        // 2. Create with AcceptWithPenalty and MaxAttempts = 3, plus seed attachment & past assignment
        var createRes2 = await _client.PostAsJsonAsync(
            $"/api/v1/instructor/cohorts/{cohortId}/assignments",
            new CreateAssignmentRequest(
                "Homework 2",
                "Project phase 1",
                now.AddDays(10),
                50m,
                LatePolicy.AcceptWithPenalty,
                10m,
                40m,
                3));
        createRes2.StatusCode.Should().Be(HttpStatusCode.Created);
        var created2 = await createRes2.Content.ReadFromJsonAsync<AssignmentDetailDto>();
        created2!.MaxAttempts.Should().Be(3);

        AssignmentAttachment seededAttachment;
        Assignment pastAssignment;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            seededAttachment = await PortalTestData.SeedAssignmentAttachmentAsync(
                db, created1.Id, fileKey: $"private/assignments/{created1.Id}/brief_{Guid.NewGuid():N}.pdf", originalFileName: "brief.pdf");
            pastAssignment = await PortalTestData.SeedAssignmentAsync(
                db, cohortId, title: "Old Quiz", dueDate: now.AddDays(-2));

            // Seed 2 existing submissions for created2 so we can verify lowering MaxAttempts below existing count is allowed (T7 C1)
            var s1 = await EnrollmentTestData.SeedStudentUserAsync(db, $"a_{Guid.NewGuid():N}@eleven.academy");
            await PortalTestData.SeedSubmissionAsync(db, created2.Id, s1.Id, attemptNumber: 1, status: SubmissionStatus.Submitted);
            await PortalTestData.SeedSubmissionAsync(db, created2.Id, s1.Id, attemptNumber: 2, status: SubmissionStatus.Submitted);
        }

        // 3. List filters: upcoming vs past
        var upcomingRes = await _client.GetAsync($"/api/v1/instructor/cohorts/{cohortId}/assignments?filter=upcoming");
        upcomingRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var upcoming = await upcomingRes.Content.ReadFromJsonAsync<PagedResult<AssignmentSummaryDto>>();
        upcoming!.TotalCount.Should().Be(2);
        upcoming.Items.Select(a => a.Id).Should().ContainInOrder(created1.Id, created2.Id);
        upcoming.Items[0].AttachmentsCount.Should().Be(1);

        var pastRes = await _client.GetAsync($"/api/v1/instructor/cohorts/{cohortId}/assignments?filter=past");
        pastRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var past = await pastRes.Content.ReadFromJsonAsync<PagedResult<AssignmentSummaryDto>>();
        past!.Items.Should().ContainSingle(a => a.Id == pastAssignment.Id);

        // 4. Detail includes read-only attachments with /api/v1/files/{key} URLs
        var detailRes = await _client.GetAsync($"/api/v1/instructor/assignments/{created1.Id}");
        detailRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var detail = await detailRes.Content.ReadFromJsonAsync<AssignmentDetailDto>();
        detail!.Attachments.Should().ContainSingle();
        detail.Attachments[0].OriginalFileName.Should().Be("brief.pdf");
        detail.Attachments[0].FileUrl.Should().Be($"/api/v1/files/{seededAttachment.FileKey}");

        // 5. Update (including lowering MaxAttempts below existing attempt count)
        var updateRes = await _client.PutAsJsonAsync(
            $"/api/v1/instructor/assignments/{created2.Id}",
            new UpdateAssignmentRequest(
                "Homework 2 Revised",
                "Updated instructions",
                now.AddDays(12),
                60m,
                LatePolicy.Reject,
                0m,
                0m,
                1));
        updateRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = await updateRes.Content.ReadFromJsonAsync<AssignmentDetailDto>();
        updated!.Title.Should().Be("Homework 2 Revised");
        updated.LatePolicy.Should().Be(LatePolicy.Reject);
        updated.MaxScore.Should().Be(60m);
        updated.MaxAttempts.Should().Be(1);

        // 6. Delete assignment without submissions -> 204
        var delRes = await _client.DeleteAsync($"/api/v1/instructor/assignments/{created1.Id}");
        delRes.StatusCode.Should().Be(HttpStatusCode.NoContent);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var deleted = await db.Assignments.IgnoreQueryFilters().FirstAsync(a => a.Id == created1.Id);
            deleted.IsDeleted.Should().BeTrue();
            var deletedAtt = await db.AssignmentAttachments.IgnoreQueryFilters().FirstAsync(a => a.Id == seededAttachment.Id);
            deletedAtt.IsDeleted.Should().BeTrue();
        }
    }

    [Theory]
    [InlineData(LatePolicy.Accept, 5, 0, 100, 1, "PenaltyPercentPerDay")]
    [InlineData(LatePolicy.Reject, 0, 10, 100, 1, "MaxPenaltyPercent")]
    [InlineData(LatePolicy.AcceptWithPenalty, 0, 20, 100, 1, "PenaltyPercentPerDay")]
    [InlineData(LatePolicy.AcceptWithPenalty, 101, 20, 100, 1, "PenaltyPercentPerDay")]
    [InlineData(LatePolicy.AcceptWithPenalty, 10, 0, 100, 1, "MaxPenaltyPercent")]
    [InlineData(LatePolicy.AcceptWithPenalty, 10, 101, 100, 1, "MaxPenaltyPercent")]
    [InlineData(LatePolicy.Accept, 0, 0, 0, 1, "MaxScore")]
    [InlineData(LatePolicy.Accept, 0, 0, 1000.01, 1, "MaxScore")]
    [InlineData(LatePolicy.Accept, 0, 0, 10.123, 1, "MaxScore")]
    [InlineData(LatePolicy.Accept, 0, 0, 100, 0, "MaxAttempts")]
    [InlineData(LatePolicy.Accept, 0, 0, 100, 21, "MaxAttempts")]
    public async Task LatePolicyAndScoreAndMaxAttemptsValidationMatrix_Returns400FieldErrors(
        LatePolicy policy,
        decimal perDay,
        decimal maxPenalty,
        decimal maxScore,
        int maxAttempts,
        string expectedField)
    {
        Guid cohortId;
        Guid instructorUserId;
        DateTimeOffset futureDue;

        using (var scope = _factory.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<ElevenDbContext>();
            futureDue = sp.GetRequiredService<FakeDateTimeProvider>().UtcNowOffset.AddDays(5);
            (cohortId, instructorUserId) = await SeedCohortWithAssignedInstructorAsync(db);
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.AssignmentsManage));

        var res = await _client.PostAsJsonAsync(
            $"/api/v1/instructor/cohorts/{cohortId}/assignments",
            new CreateAssignmentRequest(
                "Matrix Test",
                "Description",
                futureDue,
                maxScore,
                policy,
                perDay,
                maxPenalty,
                maxAttempts));

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await res.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        problem.Should().NotBeNull();
        problem!.Errors.Should().ContainKey(expectedField);
    }

    [Fact]
    public async Task Create_DueDateInPast_Returns400DueDateFieldError()
    {
        Guid cohortId;
        Guid instructorUserId;
        DateTimeOffset pastDue;

        using (var scope = _factory.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<ElevenDbContext>();
            pastDue = sp.GetRequiredService<FakeDateTimeProvider>().UtcNowOffset.AddMinutes(-5);
            (cohortId, instructorUserId) = await SeedCohortWithAssignedInstructorAsync(db);
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.AssignmentsManage));

        var res = await _client.PostAsJsonAsync(
            $"/api/v1/instructor/cohorts/{cohortId}/assignments",
            new CreateAssignmentRequest("Past Due", "Description", pastDue));

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await res.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        problem!.Errors.Should().ContainKey("DueDate");
    }

    [Fact]
    public async Task Update_MaxScoreBelowGradedSubmissionScore_Returns400MaxScoreBelowGraded()
    {
        Guid assignmentId;
        Guid instructorUserId;
        DateTimeOffset futureDue;

        using (var scope = _factory.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<ElevenDbContext>();
            futureDue = sp.GetRequiredService<FakeDateTimeProvider>().UtcNowOffset.AddDays(5);
            var (cohortId, userId) = await SeedCohortWithAssignedInstructorAsync(db);
            instructorUserId = userId;

            var assignment = await PortalTestData.SeedAssignmentAsync(db, cohortId, maxScore: 100m, dueDate: futureDue);
            assignmentId = assignment.Id;

            var student = await EnrollmentTestData.SeedStudentUserAsync(db, $"g_{Guid.NewGuid():N}@eleven.academy");
            await PortalTestData.SeedSubmissionAsync(
                db, assignmentId, student.Id, attemptNumber: 1,
                status: SubmissionStatus.Graded, score: 85m, penaltyPercent: 0m, finalScore: 85m);
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.AssignmentsManage));

        // 80 < 85 -> rejected
        var failRes = await _client.PutAsJsonAsync(
            $"/api/v1/instructor/assignments/{assignmentId}",
            new UpdateAssignmentRequest("Updated", "Desc", futureDue, 80m, LatePolicy.Accept, 0m, 0m, null));
        failRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await failRes.Content.ReadFromJsonAsync<ProblemDetails>();
        problem!.Title.Should().Be("Assignment.MaxScoreBelowGraded");

        // 85 >= 85 -> allowed
        var okRes = await _client.PutAsJsonAsync(
            $"/api/v1/instructor/assignments/{assignmentId}",
            new UpdateAssignmentRequest("Updated", "Desc", futureDue, 85m, LatePolicy.Accept, 0m, 0m, null));
        okRes.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Delete_BlockedWhileSubmissionsExist_AndAllowedAfterSubmissionsRemoved()
    {
        Guid assignmentId;
        Guid submissionId;
        Guid instructorUserId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var (cohortId, userId) = await SeedCohortWithAssignedInstructorAsync(db);
            instructorUserId = userId;

            var assignment = await PortalTestData.SeedAssignmentAsync(db, cohortId);
            assignmentId = assignment.Id;

            var student = await EnrollmentTestData.SeedStudentUserAsync(db, $"del_{Guid.NewGuid():N}@eleven.academy");
            var sub = await PortalTestData.SeedSubmissionAsync(db, assignmentId, student.Id, attemptNumber: 1);
            submissionId = sub.Id;
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.AssignmentsManage));

        // 1. Blocked with 409 Assignment.HasSubmissions
        var blockedRes = await _client.DeleteAsync($"/api/v1/instructor/assignments/{assignmentId}");
        blockedRes.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await blockedRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Assignment.HasSubmissions");

        // 2. Soft-delete submission -> delete succeeds
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var sub = await db.Submissions.FirstAsync(s => s.Id == submissionId);
            sub.IsDeleted = true;
            sub.DeletedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }

        var okRes = await _client.DeleteAsync($"/api/v1/instructor/assignments/{assignmentId}");
        okRes.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task AuthorizationAndOwnership_OtherInstructor403_AdminBypass201_Student403_Anon401()
    {
        Guid cohortId;
        Guid otherInstructorUserId;
        Guid studentUserId;
        Guid existingAssignmentId;
        DateTimeOffset futureDue;

        using (var scope = _factory.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<ElevenDbContext>();
            futureDue = sp.GetRequiredService<FakeDateTimeProvider>().UtcNowOffset.AddDays(5);

            (cohortId, _) = await SeedCohortWithAssignedInstructorAsync(db);
            var (otherUser, _) = await PortalTestData.CreateInstructorUserAsync(db);
            otherInstructorUserId = otherUser.Id;
            studentUserId = (await EnrollmentTestData.SeedStudentUserAsync(db, $"s_{Guid.NewGuid():N}@eleven.academy")).Id;
            existingAssignmentId = (await PortalTestData.SeedAssignmentAsync(db, cohortId, dueDate: futureDue)).Id;
        }

        // 1. Anonymous -> 401
        _client.DefaultRequestHeaders.Authorization = null;
        (await _client.GetAsync($"/api/v1/instructor/cohorts/{cohortId}/assignments")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // 2. Student -> 403
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(studentUserId, "stu@eleven.academy", Roles.Student));
        (await _client.GetAsync($"/api/v1/instructor/cohorts/{cohortId}/assignments")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 3. Another instructor -> 403 Access.NotCohortInstructor across all endpoints
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(otherInstructorUserId, "other@eleven.academy", Roles.Instructor, Permissions.AssignmentsManage));

        var postBlocked = await _client.PostAsJsonAsync(
            $"/api/v1/instructor/cohorts/{cohortId}/assignments",
            new CreateAssignmentRequest("Hack", "Desc", futureDue));
        postBlocked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await postBlocked.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Access.NotCohortInstructor");

        var listBlocked = await _client.GetAsync($"/api/v1/instructor/cohorts/{cohortId}/assignments");
        listBlocked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await listBlocked.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Access.NotCohortInstructor");

        var detailBlocked = await _client.GetAsync($"/api/v1/instructor/assignments/{existingAssignmentId}");
        detailBlocked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await detailBlocked.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Access.NotCohortInstructor");

        var putBlocked = await _client.PutAsJsonAsync(
            $"/api/v1/instructor/assignments/{existingAssignmentId}",
            new UpdateAssignmentRequest("Hack", "Desc", futureDue));
        putBlocked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await putBlocked.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Access.NotCohortInstructor");

        var delBlocked = await _client.DeleteAsync($"/api/v1/instructor/assignments/{existingAssignmentId}");
        delBlocked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await delBlocked.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Access.NotCohortInstructor");

        // 4. Admin with assignments.manage + cohorts.access.any bypasses ownership
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(Guid.NewGuid(), "admin@eleven.academy", Roles.Admin, Permissions.AssignmentsManage, Permissions.CohortsAccessAny));

        var adminPost = await _client.PostAsJsonAsync(
            $"/api/v1/instructor/cohorts/{cohortId}/assignments",
            new CreateAssignmentRequest("Admin Assignment", "Created via bypass", futureDue));
        adminPost.StatusCode.Should().Be(HttpStatusCode.Created);
    }
}

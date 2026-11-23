using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Attendance.DTOs;
using Eleven.Application.Attendance.Mark;
using Eleven.Domain.Attendance;
using Eleven.Domain.Constants;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Attendance;

[Collection("IntegrationTests")]
public class InstructorSessionAttendanceBulkTests(CustomWebApplicationFactory factory)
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

    private async Task<(Guid CohortId, Guid InstructorUserId, Guid PlanId)> SeedCohortWithInstructorAndPlanAsync(
        ElevenDbContext db)
    {
        var course = await CatalogTestData.SeedCourseAsync(
            db,
            slug: $"att_bulk_{Guid.NewGuid():N}",
            isPublished: false);
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"BULK_{Guid.NewGuid():N}");
        var (user, instructor) = await PortalTestData.CreateInstructorUserAsync(db);

        db.CourseInstructors.Add(new CourseInstructor
        {
            CourseId = course.Id,
            InstructorId = instructor.Id,
            DisplayOrder = 1,
            IsPrimary = true
        });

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
        await db.SaveChangesAsync();

        return (cohort.Id, user.Id, plan.Id);
    }

    [Fact]
    public async Task BulkMark_FullFirstSubsetLaterIdempotent_AndSessionDeletionGuarded()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var (cohortId, instructorUserId, planId) = await SeedCohortWithInstructorAndPlanAsync(db);
        var (s1, _) = await AttendanceTestData.SeedActiveStudentEnrollmentAsync(db, cohortId, planId: planId);
        var (s2, _) = await AttendanceTestData.SeedActiveStudentEnrollmentAsync(db, cohortId, planId: planId);
        var (s3, _) = await AttendanceTestData.SeedActiveStudentEnrollmentAsync(db, cohortId, planId: planId);

        var startsAt = new DateTimeOffset(2026, 6, 15, 10, 0, 0, TimeSpan.Zero);
        var session = await AttendanceTestData.SeedLiveSessionAsync(db, cohortId, startsAt);

        var previousNow = _clock.UtcNowOffset;
        try
        {
            _clock.SetUtcNow(startsAt.AddMinutes(20));
            AuthorizeAs(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.AttendanceMark);

            // 1. First PUT missing s3 -> 409 Attendance.RosterIncomplete listing s3
            var incompleteReq = new BulkMarkAttendanceRequest(
            [
                new BulkAttendanceEntryRequest(s1.Id, AttendanceStatus.Present),
                new BulkAttendanceEntryRequest(s2.Id, AttendanceStatus.Absent)
            ]);
            var incompleteRes = await _client.PutAsJsonAsync(
                $"/api/v1/instructor/sessions/{session.Id}/attendance",
                incompleteReq);
            incompleteRes.StatusCode.Should().Be(HttpStatusCode.Conflict);
            var incompleteProblem = await incompleteRes.Content.ReadFromJsonAsync<ProblemDetails>();
            incompleteProblem!.Title.Should().Be("Attendance.RosterIncomplete");
            incompleteProblem.Detail.Should().Contain(s3.Id.ToString());

            // 2. First PUT with full roster -> 200 (created = 3, updated = 0, unchanged = 0)
            var fullReq = new BulkMarkAttendanceRequest(
            [
                new BulkAttendanceEntryRequest(s1.Id, AttendanceStatus.Present, "On time"),
                new BulkAttendanceEntryRequest(s2.Id, AttendanceStatus.Late, "10m late"),
                new BulkAttendanceEntryRequest(s3.Id, AttendanceStatus.Excused, "Medical")
            ]);
            var fullRes = await _client.PutAsJsonAsync(
                $"/api/v1/instructor/sessions/{session.Id}/attendance",
                fullReq);
            fullRes.StatusCode.Should().Be(HttpStatusCode.OK);
            var fullDto = await fullRes.Content.ReadFromJsonAsync<BulkMarkAttendanceResultDto>();
            fullDto!.Created.Should().Be(3);
            fullDto.Updated.Should().Be(0);
            fullDto.Unchanged.Should().Be(0);
            fullDto.Counts.Should().Be(new AttendanceCounts(1, 0, 1, 1));

            // 3. Same PUT twice leaves everything unchanged (UpdatedAt stays null)
            _clock.Advance(TimeSpan.FromMinutes(10));
            var repeatRes = await _client.PutAsJsonAsync(
                $"/api/v1/instructor/sessions/{session.Id}/attendance",
                fullReq);
            repeatRes.StatusCode.Should().Be(HttpStatusCode.OK);
            var repeatDto = await repeatRes.Content.ReadFromJsonAsync<BulkMarkAttendanceResultDto>();
            repeatDto!.Created.Should().Be(0);
            repeatDto.Updated.Should().Be(0);
            repeatDto.Unchanged.Should().Be(3);

            var untouchedRecords = await db.AttendanceRecords
                .AsNoTracking()
                .Where(r => r.SessionId == session.Id)
                .ToListAsync();
            untouchedRecords.Should().OnlyContain(r => r.UpdatedAt == null && r.UpdatedBy == null);

            // 4. Later PUT with subset updates only changed record; unchanged stays without UpdatedAt
            var subsetReq = new BulkMarkAttendanceRequest(
            [
                new BulkAttendanceEntryRequest(s1.Id, AttendanceStatus.Present, "On time"),
                new BulkAttendanceEntryRequest(s2.Id, AttendanceStatus.Absent, "Marked absent")
            ]);
            var subsetRes = await _client.PutAsJsonAsync(
                $"/api/v1/instructor/sessions/{session.Id}/attendance",
                subsetReq);
            subsetRes.StatusCode.Should().Be(HttpStatusCode.OK);
            var subsetDto = await subsetRes.Content.ReadFromJsonAsync<BulkMarkAttendanceResultDto>();
            subsetDto!.Created.Should().Be(0);
            subsetDto.Updated.Should().Be(1);
            subsetDto.Unchanged.Should().Be(1);
            subsetDto.Counts.Should().Be(new AttendanceCounts(1, 1, 0, 1));

            var s1Record = await db.AttendanceRecords.AsNoTracking()
                .FirstAsync(r => r.SessionId == session.Id && r.StudentId == s1.Id);
            s1Record.UpdatedAt.Should().BeNull();

            var s2Record = await db.AttendanceRecords.AsNoTracking()
                .FirstAsync(r => r.SessionId == session.Id && r.StudentId == s2.Id);
            s2Record.UpdatedAt.Should().NotBeNull();
            s2Record.UpdatedBy.Should().Be(instructorUserId.ToString());

            // 5. Session cannot be deleted after attendance exists -> 409 Session.HasAttendance
            AuthorizeAs(Guid.NewGuid(), "admin@eleven.academy", Roles.Admin, Permissions.SessionsDelete);
            var deleteRes = await _client.DeleteAsync($"/api/v1/admin/sessions/{session.Id}");
            deleteRes.StatusCode.Should().Be(HttpStatusCode.Conflict);
            var deleteProblem = await deleteRes.Content.ReadFromJsonAsync<ProblemDetails>();
            deleteProblem!.Title.Should().Be("Session.HasAttendance");
        }
        finally
        {
            _clock.SetUtcNow(previousNow);
        }
    }

    [Fact]
    public async Task BulkMark_ValidationRejectsUnknownNonActiveDuplicates501CharsAnd501Entries()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var (cohortId, instructorUserId, planId) = await SeedCohortWithInstructorAndPlanAsync(db);
        var (activeStudent, _) = await AttendanceTestData.SeedActiveStudentEnrollmentAsync(db, cohortId, planId: planId);

        var nonActiveStudent = await EnrollmentTestData.SeedStudentUserAsync(
            db,
            $"nonactive_{Guid.NewGuid():N}@eleven.academy");
        await EnrollmentTestData.SeedEnrollmentAsync(
            db,
            nonActiveStudent.Id,
            cohortId,
            planId,
            EnrollmentStatus.Suspended);

        var unknownStudentId = Guid.NewGuid();
        var startsAt = new DateTimeOffset(2026, 6, 20, 10, 0, 0, TimeSpan.Zero);
        var session = await AttendanceTestData.SeedLiveSessionAsync(db, cohortId, startsAt);

        var previousNow = _clock.UtcNowOffset;
        try
        {
            _clock.SetUtcNow(startsAt.AddMinutes(5));
            AuthorizeAs(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.AttendanceMark);

            // 1. Unknown + non-Active + duplicate studentId -> 400 on entries[i].studentId
            var badRosterReq = new BulkMarkAttendanceRequest(
            [
                new BulkAttendanceEntryRequest(activeStudent.Id, AttendanceStatus.Present),
                new BulkAttendanceEntryRequest(activeStudent.Id, AttendanceStatus.Absent),
                new BulkAttendanceEntryRequest(nonActiveStudent.Id, AttendanceStatus.Present),
                new BulkAttendanceEntryRequest(unknownStudentId, AttendanceStatus.Late)
            ]);
            var badRosterRes = await _client.PutAsJsonAsync(
                $"/api/v1/instructor/sessions/{session.Id}/attendance",
                badRosterReq);
            badRosterRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var badRosterProblem = await badRosterRes.Content.ReadFromJsonAsync<ValidationProblemDetails>();
            badRosterProblem!.Errors.Keys.Should().Contain("entries[1].studentId");
            badRosterProblem.Errors.Keys.Should().Contain("entries[2].studentId");
            badRosterProblem.Errors.Keys.Should().Contain("entries[3].studentId");

            // 2. Notes of 501 chars -> 400
            var longNotesReq = new BulkMarkAttendanceRequest(
            [
                new BulkAttendanceEntryRequest(activeStudent.Id, AttendanceStatus.Present, new string('x', 501))
            ]);
            var longNotesRes = await _client.PutAsJsonAsync(
                $"/api/v1/instructor/sessions/{session.Id}/attendance",
                longNotesReq);
            longNotesRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            // 3. 501 entries -> 400
            var tooManyEntries = Enumerable.Range(0, 501)
                .Select(_ => new BulkAttendanceEntryRequest(activeStudent.Id, AttendanceStatus.Present))
                .ToList();
            var tooManyRes = await _client.PutAsJsonAsync(
                $"/api/v1/instructor/sessions/{session.Id}/attendance",
                new BulkMarkAttendanceRequest(tooManyEntries));
            tooManyRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }
        finally
        {
            _clock.SetUtcNow(previousNow);
        }
    }

    [Fact]
    public async Task BulkMark_TimeWindowsOverrideAndAuthChecks()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var (cohortId, instructorUserId, planId) = await SeedCohortWithInstructorAndPlanAsync(db);
        var (otherInstructor, _) = await PortalTestData.CreateInstructorUserAsync(db);
        var (student, _) = await AttendanceTestData.SeedActiveStudentEnrollmentAsync(db, cohortId, planId: planId);

        var startsAt = new DateTimeOffset(2026, 7, 10, 12, 0, 0, TimeSpan.Zero);
        var endsAt = startsAt.AddHours(2);
        var session = await AttendanceTestData.SeedInPersonSessionAsync(db, cohortId, startsAt, endsAt);
        var payload = new BulkMarkAttendanceRequest(
            [new BulkAttendanceEntryRequest(student.Id, AttendanceStatus.Present)]);

        var previousNow = _clock.UtcNowOffset;
        try
        {
            _clock.SetUtcNow(startsAt.AddMinutes(10));

            // 1. Anonymous -> 401
            _client.DefaultRequestHeaders.Authorization = null;
            var anonRes = await _client.PutAsJsonAsync(
                $"/api/v1/instructor/sessions/{session.Id}/attendance",
                payload);
            anonRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

            // 2. Student -> 403
            AuthorizeAs(student.Id, student.Email!, Roles.Student);
            var studentRes = await _client.PutAsJsonAsync(
                $"/api/v1/instructor/sessions/{session.Id}/attendance",
                payload);
            studentRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

            // 3. Another instructor -> 403 Access.NotCohortInstructor
            AuthorizeAs(otherInstructor.Id, otherInstructor.Email!, Roles.Instructor, Permissions.AttendanceMark);
            var otherRes = await _client.PutAsJsonAsync(
                $"/api/v1/instructor/sessions/{session.Id}/attendance",
                payload);
            otherRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await otherRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title
                .Should().Be("Access.NotCohortInstructor");

            // 4. Before session start -> 409 Attendance.SessionNotStarted
            _clock.SetUtcNow(startsAt.AddMinutes(-5));
            AuthorizeAs(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.AttendanceMark);
            var beforeRes = await _client.PutAsJsonAsync(
                $"/api/v1/instructor/sessions/{session.Id}/attendance",
                payload);
            beforeRes.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await beforeRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title
                .Should().Be("Attendance.SessionNotStarted");

            // 5. After edit window -> 409 Attendance.EditWindowClosed for instructor
            _clock.SetUtcNow(endsAt.AddDays(7).AddMinutes(1));
            var afterRes = await _client.PutAsJsonAsync(
                $"/api/v1/instructor/sessions/{session.Id}/attendance",
                payload);
            afterRes.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await afterRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title
                .Should().Be("Attendance.EditWindowClosed");

            // 6. Holder of attendance.override (+ cohorts.access.any) passes after window
            AuthorizeAs(
                Guid.NewGuid(),
                "admin@eleven.academy",
                Roles.Admin,
                Permissions.AttendanceMark,
                Permissions.AttendanceOverride,
                Permissions.CohortsAccessAny);
            var overrideRes = await _client.PutAsJsonAsync(
                $"/api/v1/instructor/sessions/{session.Id}/attendance",
                payload);
            overrideRes.StatusCode.Should().Be(HttpStatusCode.OK);
            var overrideDto = await overrideRes.Content.ReadFromJsonAsync<BulkMarkAttendanceResultDto>();
            overrideDto!.Created.Should().Be(1);
            overrideDto.Counts.Should().Be(new AttendanceCounts(1, 0, 0, 0));
        }
        finally
        {
            _clock.SetUtcNow(previousNow);
        }
    }

    [Fact]
    public async Task BulkMark_ParallelPuts_CreateNoDuplicatesAndNeverCorruptData()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var (cohortId, instructorUserId, planId) = await SeedCohortWithInstructorAndPlanAsync(db);
        var (s1, _) = await AttendanceTestData.SeedActiveStudentEnrollmentAsync(db, cohortId, planId: planId);
        var (s2, _) = await AttendanceTestData.SeedActiveStudentEnrollmentAsync(db, cohortId, planId: planId);

        var startsAt = new DateTimeOffset(2026, 7, 20, 10, 0, 0, TimeSpan.Zero);
        var session = await AttendanceTestData.SeedLiveSessionAsync(db, cohortId, startsAt);

        var jwt = BuildJwt(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.AttendanceMark);
        using var client1 = _factory.CreateClient();
        using var client2 = _factory.CreateClient();
        client1.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        client2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);

        var payload1 = new BulkMarkAttendanceRequest(
        [
            new BulkAttendanceEntryRequest(s1.Id, AttendanceStatus.Present, "c1"),
            new BulkAttendanceEntryRequest(s2.Id, AttendanceStatus.Absent, "c1")
        ]);
        var payload2 = new BulkMarkAttendanceRequest(
        [
            new BulkAttendanceEntryRequest(s1.Id, AttendanceStatus.Late, "c2"),
            new BulkAttendanceEntryRequest(s2.Id, AttendanceStatus.Excused, "c2")
        ]);

        var previousNow = _clock.UtcNowOffset;
        try
        {
            _clock.SetUtcNow(startsAt.AddMinutes(15));

            var responses = await Task.WhenAll(
                client1.PutAsJsonAsync($"/api/v1/instructor/sessions/{session.Id}/attendance", payload1),
                client2.PutAsJsonAsync($"/api/v1/instructor/sessions/{session.Id}/attendance", payload2));

            responses.Should().OnlyContain(r =>
                r.StatusCode == HttpStatusCode.OK || r.StatusCode == HttpStatusCode.Conflict);
            responses.Should().Contain(r => r.StatusCode == HttpStatusCode.OK);

            foreach (var r in responses.Where(r => r.StatusCode == HttpStatusCode.Conflict))
            {
                var problem = await r.Content.ReadFromJsonAsync<ProblemDetails>();
                problem!.Title.Should().Be("Attendance.ConcurrentUpdate");
            }

            var saved = await db.AttendanceRecords
                .AsNoTracking()
                .Where(r => r.SessionId == session.Id)
                .ToListAsync();

            saved.Should().HaveCount(2);
            saved.Select(r => r.StudentId).Should().BeEquivalentTo([s1.Id, s2.Id]);
            // Consistent state (both from payload1 or both from payload2 if sequential, never mixed partial state)
            var notes = saved.Select(r => r.Notes).Distinct().ToList();
            notes.Should().HaveCount(1);
        }
        finally
        {
            _clock.SetUtcNow(previousNow);
        }
    }
}

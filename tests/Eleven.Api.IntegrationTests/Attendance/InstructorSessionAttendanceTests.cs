using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Attendance.DTOs;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Attendance;
using Eleven.Domain.Constants;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Attendance;

[Collection("IntegrationTests")]
public class InstructorSessionAttendanceTests(CustomWebApplicationFactory factory)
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

    private async Task<(Guid CohortId, Guid InstructorUserId)> SeedCohortWithInstructorAsync(ElevenDbContext db)
    {
        var course = await CatalogTestData.SeedCourseAsync(
            db,
            slug: $"att_roster_{Guid.NewGuid():N}",
            isPublished: false);
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"ROSTER_{Guid.NewGuid():N}");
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

    private static async Task<Guid> SeedStudentWithStatusAsync(
        ElevenDbContext db,
        Guid cohortId,
        Guid planId,
        string firstName,
        string lastName,
        EnrollmentStatus status)
    {
        var student = await EnrollmentTestData.SeedStudentUserAsync(
            db,
            $"st_{Guid.NewGuid():N}@eleven.academy");
        student.FirstName = firstName;
        student.LastName = lastName;
        await db.SaveChangesAsync();

        await EnrollmentTestData.SeedEnrollmentAsync(
            db,
            student.Id,
            cohortId,
            planId,
            status);

        return student.Id;
    }

    [Fact]
    public async Task GetRoster_ActiveOnly_LeftJoinsRecordsOrderedByName_AndSetsIsTaken()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var rosterService = scope.ServiceProvider.GetRequiredService<IAttendanceRosterService>();

        var (cohortId, instructorUserId) = await SeedCohortWithInstructorAsync(db);
        var courseId = db.Cohorts.Where(c => c.Id == cohortId).Select(c => c.CourseId).First();
        var plan = new PricingPlan
        {
            Id = Guid.NewGuid(),
            CourseId = courseId,
            Type = PricingPlanType.Full,
            Price = 1000m,
            InstallmentsCount = 1,
            IsActive = true
        };
        db.PricingPlans.Add(plan);
        await db.SaveChangesAsync();

        var zoeId = await SeedStudentWithStatusAsync(db, cohortId, plan.Id, "Zoe", "Adams", EnrollmentStatus.Active);
        var amyId = await SeedStudentWithStatusAsync(db, cohortId, plan.Id, "Amy", "Brown", EnrollmentStatus.Active);
        _ = await SeedStudentWithStatusAsync(db, cohortId, plan.Id, "Carl", "Cancelled", EnrollmentStatus.Cancelled);
        _ = await SeedStudentWithStatusAsync(db, cohortId, plan.Id, "Sam", "Suspended", EnrollmentStatus.Suspended);
        _ = await SeedStudentWithStatusAsync(db, cohortId, plan.Id, "Dan", "Completed", EnrollmentStatus.Completed);

        var startsAt = new DateTimeOffset(2026, 6, 10, 10, 0, 0, TimeSpan.Zero);
        var endsAt = startsAt.AddHours(2);
        var session = await AttendanceTestData.SeedLiveSessionAsync(db, cohortId, startsAt, endsAt);

        var previousNow = _clock.UtcNowOffset;
        try
        {
            _clock.SetUtcNow(startsAt.AddMinutes(30));
            AuthorizeAs(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.AttendanceMark);

            // Initially no records: isTaken = false, both Active students have null RecordId/Status/Notes
            var initialResponse = await _client.GetAsync($"/api/v1/instructor/sessions/{session.Id}/attendance");
            initialResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var initialDto = await initialResponse.Content.ReadFromJsonAsync<SessionRosterDto>();
            initialDto.Should().NotBeNull();
            initialDto!.IsTaken.Should().BeFalse();
            initialDto.CanMark.Should().BeTrue();
            initialDto.WindowClosesAt.Should().Be(endsAt.ToUniversalTime().AddDays(7));
            initialDto.Items.Should().HaveCount(2);
            initialDto.Items.Select(i => i.StudentId).Should().ContainInOrder(amyId, zoeId);
            initialDto.Items[0].StudentName.Should().Be("Amy Brown");
            initialDto.Items[1].StudentName.Should().Be("Zoe Adams");
            initialDto.Items.Should().OnlyContain(i => i.RecordId == null && i.Status == null && i.Notes == null);

            // GetRosterIdsAsync returns only Active student IDs
            var rosterIds = await rosterService.GetRosterIdsAsync(cohortId);
            rosterIds.Should().BeEquivalentTo([amyId, zoeId]);

            // Seed one existing attendance record for Zoe; Amy stays unmarked
            var record = await AttendanceTestData.SeedRecordAsync(
                db,
                session.Id,
                zoeId,
                AttendanceStatus.Late,
                notes: "Joined 10m late",
                markedBy: instructorUserId.ToString(),
                markedAt: startsAt.AddMinutes(15));

            var mergedResponse = await _client.GetAsync($"/api/v1/instructor/sessions/{session.Id}/attendance");
            mergedResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var mergedDto = await mergedResponse.Content.ReadFromJsonAsync<SessionRosterDto>();
            mergedDto.Should().NotBeNull();
            mergedDto!.IsTaken.Should().BeTrue();
            mergedDto.Items.Should().HaveCount(2);

            var amyItem = mergedDto.Items[0];
            amyItem.StudentId.Should().Be(amyId);
            amyItem.RecordId.Should().BeNull();
            amyItem.Status.Should().BeNull();
            amyItem.Notes.Should().BeNull();

            var zoeItem = mergedDto.Items[1];
            zoeItem.StudentId.Should().Be(zoeId);
            zoeItem.RecordId.Should().Be(record.Id);
            zoeItem.Status.Should().Be(AttendanceStatus.Late);
            zoeItem.Notes.Should().Be("Joined 10m late");
        }
        finally
        {
            _clock.SetUtcNow(previousNow);
        }
    }

    [Fact]
    public async Task GetRoster_CanMark_TracksStartTimeEditWindowAndOverride()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var (cohortId, instructorUserId) = await SeedCohortWithInstructorAsync(db);
        var startsAt = new DateTimeOffset(2026, 7, 1, 14, 0, 0, TimeSpan.Zero);
        var endsAt = startsAt.AddHours(3);
        var session = await AttendanceTestData.SeedInPersonSessionAsync(db, cohortId, startsAt, endsAt);
        var expectedWindowClose = endsAt.ToUniversalTime().AddDays(7);

        var previousNow = _clock.UtcNowOffset;
        try
        {
            AuthorizeAs(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.AttendanceMark);

            // 1. Before session start -> canMark is false
            _clock.SetUtcNow(startsAt.AddMinutes(-1));
            var beforeRes = await _client.GetAsync($"/api/v1/instructor/sessions/{session.Id}/attendance");
            beforeRes.StatusCode.Should().Be(HttpStatusCode.OK);
            var beforeDto = await beforeRes.Content.ReadFromJsonAsync<SessionRosterDto>();
            beforeDto!.CanMark.Should().BeFalse();
            beforeDto.WindowClosesAt.Should().Be(expectedWindowClose);

            // 2. Inside window -> canMark is true
            _clock.SetUtcNow(expectedWindowClose.AddSeconds(-1));
            var insideRes = await _client.GetAsync($"/api/v1/instructor/sessions/{session.Id}/attendance");
            insideRes.StatusCode.Should().Be(HttpStatusCode.OK);
            (await insideRes.Content.ReadFromJsonAsync<SessionRosterDto>())!.CanMark.Should().BeTrue();

            // 3. After edit window -> canMark is false for instructor without override
            _clock.SetUtcNow(expectedWindowClose.AddSeconds(1));
            var afterRes = await _client.GetAsync($"/api/v1/instructor/sessions/{session.Id}/attendance");
            afterRes.StatusCode.Should().Be(HttpStatusCode.OK);
            var afterDto = await afterRes.Content.ReadFromJsonAsync<SessionRosterDto>();
            afterDto!.CanMark.Should().BeFalse();
            afterDto.WindowClosesAt.Should().Be(expectedWindowClose);

            // 4. After edit window with attendance.override (+ cohorts.access.any admin) -> canMark is true
            AuthorizeAs(
                Guid.NewGuid(),
                "admin@eleven.academy",
                Roles.Admin,
                Permissions.AttendanceMark,
                Permissions.AttendanceOverride,
                Permissions.CohortsAccessAny);
            var overrideRes = await _client.GetAsync($"/api/v1/instructor/sessions/{session.Id}/attendance");
            overrideRes.StatusCode.Should().Be(HttpStatusCode.OK);
            (await overrideRes.Content.ReadFromJsonAsync<SessionRosterDto>())!.CanMark.Should().BeTrue();
        }
        finally
        {
            _clock.SetUtcNow(previousNow);
        }
    }

    [Fact]
    public async Task GetRoster_RecordedUnknownAndAuthChecks_EnforceRulesAndPermissions()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var (cohortId, instructorUserId) = await SeedCohortWithInstructorAsync(db);
        var (otherInstructorUser, _) = await PortalTestData.CreateInstructorUserAsync(db);
        var (studentUser, _) = await AttendanceTestData.SeedActiveStudentEnrollmentAsync(db, cohortId);

        var startsAt = new DateTimeOffset(2026, 8, 1, 9, 0, 0, TimeSpan.Zero);
        var liveSession = await AttendanceTestData.SeedLiveSessionAsync(db, cohortId, startsAt);
        var recordedSession = await AttendanceTestData.SeedRecordedSessionAsync(db, cohortId, startsAt);

        // 1. Anonymous -> 401
        _client.DefaultRequestHeaders.Authorization = null;
        var anonRes = await _client.GetAsync($"/api/v1/instructor/sessions/{liveSession.Id}/attendance");
        anonRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // 2. Student -> 403
        AuthorizeAs(studentUser.Id, studentUser.Email!, Roles.Student);
        var studentRes = await _client.GetAsync($"/api/v1/instructor/sessions/{liveSession.Id}/attendance");
        studentRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 3. Another instructor -> 403 Access.NotCohortInstructor
        AuthorizeAs(otherInstructorUser.Id, otherInstructorUser.Email!, Roles.Instructor, Permissions.AttendanceMark);
        var otherRes = await _client.GetAsync($"/api/v1/instructor/sessions/{liveSession.Id}/attendance");
        otherRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var otherProblem = await otherRes.Content.ReadFromJsonAsync<ProblemDetails>();
        otherProblem!.Title.Should().Be("Access.NotCohortInstructor");

        // 4. cohorts.access.any bypass -> 200
        AuthorizeAs(
            Guid.NewGuid(),
            "admin@eleven.academy",
            Roles.Admin,
            Permissions.AttendanceMark,
            Permissions.CohortsAccessAny);
        var bypassRes = await _client.GetAsync($"/api/v1/instructor/sessions/{liveSession.Id}/attendance");
        bypassRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // 5. Unknown session -> 404
        AuthorizeAs(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.AttendanceMark);
        var notFoundRes = await _client.GetAsync($"/api/v1/instructor/sessions/{Guid.NewGuid()}/attendance");
        notFoundRes.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // 6. Recorded session -> 409 Attendance.SessionNotTrackable
        var recordedRes = await _client.GetAsync($"/api/v1/instructor/sessions/{recordedSession.Id}/attendance");
        recordedRes.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var recordedProblem = await recordedRes.Content.ReadFromJsonAsync<ProblemDetails>();
        recordedProblem!.Title.Should().Be("Attendance.SessionNotTrackable");
    }
}

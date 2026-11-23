using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Attendance.DTOs;
using Eleven.Application.Attendance.Update;
using Eleven.Domain.Attendance;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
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
public class AttendanceUpdateIntegrationTests(CustomWebApplicationFactory factory)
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

    private async Task<(Guid CohortId, Guid InstructorUserId, Guid SessionId, AttendanceRecord Record)> SeedRecordScenarioAsync(
        ElevenDbContext db,
        DateTimeOffset startsAt,
        AttendanceStatus status = AttendanceStatus.Absent,
        string? notes = "Initial note")
    {
        var course = await CatalogTestData.SeedCourseAsync(
            db,
            slug: $"att_upd_{Guid.NewGuid():N}",
            isPublished: false);
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"UPD_{Guid.NewGuid():N}");
        var (user, instructor) = await PortalTestData.CreateInstructorUserAsync(db);

        db.CourseInstructors.Add(new CourseInstructor
        {
            CourseId = course.Id,
            InstructorId = instructor.Id,
            DisplayOrder = 1,
            IsPrimary = true
        });
        await db.SaveChangesAsync();

        var session = await AttendanceTestData.SeedLiveSessionAsync(db, cohort.Id, startsAt, startsAt.AddHours(2));
        var (student, _) = await AttendanceTestData.SeedActiveStudentEnrollmentAsync(db, cohort.Id);
        var record = await AttendanceTestData.SeedRecordAsync(
            db,
            session.Id,
            student.Id,
            status,
            notes,
            markedBy: user.Id.ToString(),
            markedAt: startsAt.AddMinutes(5));

        return (cohort.Id, user.Id, session.Id, record);
    }

    [Fact]
    public async Task InstructorPatch_UpdatesStatusAndNotes_ClearsEmptyNotes_AndValidatesInput()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var startsAt = new DateTimeOffset(2026, 6, 10, 10, 0, 0, TimeSpan.Zero);
        var (_, instructorUserId, _, record) = await SeedRecordScenarioAsync(db, startsAt, AttendanceStatus.Absent, "Initial note");

        var previousNow = _clock.UtcNowOffset;
        try
        {
            var editAt = startsAt.AddHours(3);
            _clock.SetUtcNow(editAt);
            AuthorizeAs(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.AttendanceMark);

            // 1. Sending nothing -> 400 validation error
            var emptyRes = await _client.PatchAsJsonAsync(
                $"/api/v1/instructor/attendance/{record.Id}",
                new UpdateAttendanceRequest());
            emptyRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            // 2. 501-char notes -> 400 validation error
            var tooLongRes = await _client.PatchAsJsonAsync(
                $"/api/v1/instructor/attendance/{record.Id}",
                new UpdateAttendanceRequest(Notes: new string('a', 501)));
            tooLongRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            // 3. Status-only update leaves notes unchanged and sets UpdatedBy/UpdatedAt
            var statusOnlyRes = await _client.PatchAsJsonAsync(
                $"/api/v1/instructor/attendance/{record.Id}",
                new UpdateAttendanceRequest(Status: AttendanceStatus.Late));
            statusOnlyRes.StatusCode.Should().Be(HttpStatusCode.OK);
            var statusOnlyDto = await statusOnlyRes.Content.ReadFromJsonAsync<AttendanceRecordDto>();
            statusOnlyDto!.Status.Should().Be(AttendanceStatus.Late);
            statusOnlyDto.Notes.Should().Be("Initial note");
            statusOnlyDto.UpdatedBy.Should().Be(instructorUserId.ToString());
            statusOnlyDto.UpdatedAt.Should().Be(editAt);

            // 4. Same values again do NOT touch UpdatedAt
            _clock.Advance(TimeSpan.FromMinutes(10));
            var noChangeRes = await _client.PatchAsJsonAsync(
                $"/api/v1/instructor/attendance/{record.Id}",
                new UpdateAttendanceRequest(Status: AttendanceStatus.Late));
            noChangeRes.StatusCode.Should().Be(HttpStatusCode.OK);
            (await noChangeRes.Content.ReadFromJsonAsync<AttendanceRecordDto>())!.UpdatedAt.Should().Be(editAt);

            // 5. Update both status and notes
            var edit2At = editAt.AddMinutes(20);
            _clock.SetUtcNow(edit2At);
            var bothRes = await _client.PatchAsJsonAsync(
                $"/api/v1/instructor/attendance/{record.Id}",
                new UpdateAttendanceRequest(AttendanceStatus.Present, "Joined on camera"));
            bothRes.StatusCode.Should().Be(HttpStatusCode.OK);
            var bothDto = await bothRes.Content.ReadFromJsonAsync<AttendanceRecordDto>();
            bothDto!.Status.Should().Be(AttendanceStatus.Present);
            bothDto.Notes.Should().Be("Joined on camera");
            bothDto.UpdatedAt.Should().Be(edit2At);

            // 6. Empty string clears notes
            var clearRes = await _client.PatchAsJsonAsync(
                $"/api/v1/instructor/attendance/{record.Id}",
                new UpdateAttendanceRequest(Notes: ""));
            clearRes.StatusCode.Should().Be(HttpStatusCode.OK);
            var clearedDto = await clearRes.Content.ReadFromJsonAsync<AttendanceRecordDto>();
            clearedDto!.Status.Should().Be(AttendanceStatus.Present);
            clearedDto.Notes.Should().BeNull();
        }
        finally
        {
            _clock.SetUtcNow(previousNow);
        }
    }

    [Fact]
    public async Task Patch_EditWindowAdminOverrideOwnershipAndAuthGuards()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var startsAt = new DateTimeOffset(2026, 7, 1, 10, 0, 0, TimeSpan.Zero);
        var (_, instructorUserId, _, record) = await SeedRecordScenarioAsync(db, startsAt);
        var (otherInstructor, _) = await PortalTestData.CreateInstructorUserAsync(db);
        var studentUser = await EnrollmentTestData.SeedStudentUserAsync(db, $"st_{Guid.NewGuid():N}@eleven.academy");

        var previousNow = _clock.UtcNowOffset;
        try
        {
            _clock.SetUtcNow(startsAt.AddHours(3));
            var payload = new UpdateAttendanceRequest(Status: AttendanceStatus.Excused, Notes: "Approved");

            // 1. Anonymous -> 401 on both routes
            _client.DefaultRequestHeaders.Authorization = null;
            (await _client.PatchAsJsonAsync($"/api/v1/instructor/attendance/{record.Id}", payload))
                .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await _client.PatchAsJsonAsync($"/api/v1/admin/attendance/{record.Id}", payload))
                .StatusCode.Should().Be(HttpStatusCode.Unauthorized);

            // 2. Student -> 403 on both routes
            AuthorizeAs(studentUser.Id, studentUser.Email!, Roles.Student);
            (await _client.PatchAsJsonAsync($"/api/v1/instructor/attendance/{record.Id}", payload))
                .StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await _client.PatchAsJsonAsync($"/api/v1/admin/attendance/{record.Id}", payload))
                .StatusCode.Should().Be(HttpStatusCode.Forbidden);

            // 3. Another instructor -> 403 on instructor route; assigned instructor -> 403 on admin route
            AuthorizeAs(otherInstructor.Id, otherInstructor.Email!, Roles.Instructor, Permissions.AttendanceMark);
            var otherRes = await _client.PatchAsJsonAsync($"/api/v1/instructor/attendance/{record.Id}", payload);
            otherRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await otherRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Access.NotCohortInstructor");

            AuthorizeAs(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.AttendanceMark);
            (await _client.PatchAsJsonAsync($"/api/v1/admin/attendance/{record.Id}", payload))
                .StatusCode.Should().Be(HttpStatusCode.Forbidden);

            // 4. Unknown record id -> 404 on both routes
            (await _client.PatchAsJsonAsync($"/api/v1/instructor/attendance/{Guid.NewGuid()}", payload))
                .StatusCode.Should().Be(HttpStatusCode.NotFound);

            AuthorizeAs(Guid.NewGuid(), "admin@eleven.academy", Roles.Admin, Permissions.AttendanceOverride);
            (await _client.PatchAsJsonAsync($"/api/v1/admin/attendance/{Guid.NewGuid()}", payload))
                .StatusCode.Should().Be(HttpStatusCode.NotFound);

            // 5. After edit window -> instructor gets 409 Attendance.EditWindowClosed; admin still works on any cohort
            _clock.SetUtcNow(startsAt.AddHours(2).AddDays(7).AddMinutes(1));
            AuthorizeAs(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.AttendanceMark);
            var expiredRes = await _client.PatchAsJsonAsync($"/api/v1/instructor/attendance/{record.Id}", payload);
            expiredRes.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await expiredRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Attendance.EditWindowClosed");

            var adminId = Guid.NewGuid();
            AuthorizeAs(adminId, "admin@eleven.academy", Roles.Admin, Permissions.AttendanceOverride);
            var adminRes = await _client.PatchAsJsonAsync($"/api/v1/admin/attendance/{record.Id}", payload);
            adminRes.StatusCode.Should().Be(HttpStatusCode.OK);
            var adminDto = await adminRes.Content.ReadFromJsonAsync<AttendanceRecordDto>();
            adminDto!.Status.Should().Be(AttendanceStatus.Excused);
            adminDto.Notes.Should().Be("Approved");
            adminDto.UpdatedBy.Should().Be(adminId.ToString());
        }
        finally
        {
            _clock.SetUtcNow(previousNow);
        }
    }

    [Fact]
    public async Task Patch_ParallelUpdates_Return409OrConsistentFinalState()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var startsAt = new DateTimeOffset(2026, 7, 15, 10, 0, 0, TimeSpan.Zero);
        var (_, instructorUserId, _, record) = await SeedRecordScenarioAsync(db, startsAt, AttendanceStatus.Absent, "old");

        var jwt = BuildJwt(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.AttendanceMark);
        using var c1 = _factory.CreateClient();
        using var c2 = _factory.CreateClient();
        c1.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        c2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);

        var p1 = new UpdateAttendanceRequest(AttendanceStatus.Present, "update-1");
        var p2 = new UpdateAttendanceRequest(AttendanceStatus.Late, "update-2");

        var previousNow = _clock.UtcNowOffset;
        try
        {
            _clock.SetUtcNow(startsAt.AddHours(3));

            var responses = await Task.WhenAll(
                c1.PatchAsJsonAsync($"/api/v1/instructor/attendance/{record.Id}", p1),
                c2.PatchAsJsonAsync($"/api/v1/instructor/attendance/{record.Id}", p2));

            responses.Should().OnlyContain(r =>
                r.StatusCode == HttpStatusCode.OK || r.StatusCode == HttpStatusCode.Conflict);
            responses.Should().Contain(r => r.StatusCode == HttpStatusCode.OK);

            foreach (var r in responses.Where(r => r.StatusCode == HttpStatusCode.Conflict))
            {
                (await r.Content.ReadFromJsonAsync<ProblemDetails>())!.Title
                    .Should().Be("Attendance.ConcurrentUpdate");
            }

            var finalRecord = await db.AttendanceRecords.AsNoTracking().FirstAsync(r => r.Id == record.Id);
            var validPair1 = finalRecord.Status == AttendanceStatus.Present && finalRecord.Notes == "update-1";
            var validPair2 = finalRecord.Status == AttendanceStatus.Late && finalRecord.Notes == "update-2";
            (validPair1 || validPair2).Should().BeTrue();
        }
        finally
        {
            _clock.SetUtcNow(previousNow);
        }
    }
}

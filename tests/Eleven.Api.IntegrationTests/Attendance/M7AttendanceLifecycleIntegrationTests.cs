using System.Diagnostics;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Attendance.DTOs;
using Eleven.Application.Attendance.Mark;
using Eleven.Application.Attendance.Update;
using Eleven.Domain.Attendance;
using Eleven.Domain.Constants;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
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

namespace Eleven.Api.IntegrationTests.Attendance;

[Collection("IntegrationTests")]
public class M7AttendanceLifecycleIntegrationTests(CustomWebApplicationFactory factory)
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

    private static async Task<(Guid CohortId, Guid InstructorUserId, Guid PlanId)> SeedCohortAsync(ElevenDbContext db)
    {
        var course = await CatalogTestData.SeedCourseAsync(
            db,
            slug: $"m7_e2e_{Guid.NewGuid():N}",
            isPublished: false);
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"M7E2E_{Guid.NewGuid():N}");
        var (instUser, instructor) = await PortalTestData.CreateInstructorUserAsync(db);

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

        return (cohort.Id, instUser.Id, plan.Id);
    }

    [Fact]
    public async Task Lifecycle_RosterBulkPatchWindowOverrideGridSummaryAndStudentView()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var (cohortId, instructorUserId, planId) = await SeedCohortAsync(db);

        var (alice, _) = await AttendanceTestData.SeedActiveStudentEnrollmentAsync(db, cohortId, planId: planId);
        alice.FirstName = "Alice";
        alice.LastName = "One";
        var (bob, _) = await AttendanceTestData.SeedActiveStudentEnrollmentAsync(db, cohortId, planId: planId);
        bob.FirstName = "Bob";
        bob.LastName = "Two";
        await db.SaveChangesAsync();

        var s1Start = new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);
        var s1End = s1Start.AddHours(2);
        var s2Start = s1Start.AddDays(10);
        var s2End = s2Start.AddHours(2);

        var s1 = await AttendanceTestData.SeedLiveSessionAsync(db, cohortId, s1Start, s1End, title: "Week 1 Live");
        var s2 = await AttendanceTestData.SeedInPersonSessionAsync(db, cohortId, s2Start, s2End, title: "Week 2 Lab");
        _ = await AttendanceTestData.SeedRecordedSessionAsync(db, cohortId, s1Start.AddDays(1), title: "Recorded Bonus");

        var previousNow = _clock.UtcNowOffset;
        try
        {
            // 1. Instructor loads roster right after S1 starts
            _clock.SetUtcNow(s1Start.AddMinutes(10));
            AuthorizeAs(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.AttendanceMark);

            var rosterRes = await _client.GetAsync($"/api/v1/instructor/sessions/{s1.Id}/attendance");
            rosterRes.StatusCode.Should().Be(HttpStatusCode.OK);
            var roster = await rosterRes.Content.ReadFromJsonAsync<SessionRosterDto>();
            roster!.IsTaken.Should().BeFalse();
            roster.CanMark.Should().BeTrue();
            roster.Items.Select(i => i.StudentId).Should().ContainInOrder(alice.Id, bob.Id);

            // 2. First PUT missing Bob -> 409 Attendance.RosterIncomplete
            var partialPut = await _client.PutAsJsonAsync(
                $"/api/v1/instructor/sessions/{s1.Id}/attendance",
                new BulkMarkAttendanceRequest([new BulkAttendanceEntryRequest(alice.Id, AttendanceStatus.Present)]));
            partialPut.StatusCode.Should().Be(HttpStatusCode.Conflict);
            var partialProblem = await partialPut.Content.ReadFromJsonAsync<ProblemDetails>();
            partialProblem!.Title.Should().Be("Attendance.RosterIncomplete");
            partialProblem.Detail.Should().Contain(bob.Id.ToString());

            // 3. Full PUT succeeds
            var fullPut = await _client.PutAsJsonAsync(
                $"/api/v1/instructor/sessions/{s1.Id}/attendance",
                new BulkMarkAttendanceRequest(
                [
                    new BulkAttendanceEntryRequest(alice.Id, AttendanceStatus.Present, "Private instructor note"),
                    new BulkAttendanceEntryRequest(bob.Id, AttendanceStatus.Absent, "No show")
                ]));
            fullPut.StatusCode.Should().Be(HttpStatusCode.OK);
            var fullPutDto = await fullPut.Content.ReadFromJsonAsync<BulkMarkAttendanceResultDto>();
            fullPutDto!.Created.Should().Be(2);
            fullPutDto.Counts.Should().Be(new AttendanceCounts(1, 1, 0, 0));

            // Reload roster to get record IDs
            var takenRoster = await _client.GetFromJsonAsync<SessionRosterDto>(
                $"/api/v1/instructor/sessions/{s1.Id}/attendance");
            takenRoster!.IsTaken.Should().BeTrue();
            var aliceS1RecordId = takenRoster.Items.Single(i => i.StudentId == alice.Id).RecordId!.Value;
            var bobS1RecordId = takenRoster.Items.Single(i => i.StudentId == bob.Id).RecordId!.Value;

            // 4. Instructor PATCHes Bob's record inside edit window
            var patchBob = await _client.PatchAsJsonAsync(
                $"/api/v1/instructor/attendance/{bobS1RecordId}",
                new UpdateAttendanceRequest(AttendanceStatus.Late, "Arrived 15m late"));
            patchBob.StatusCode.Should().Be(HttpStatusCode.OK);
            (await patchBob.Content.ReadFromJsonAsync<AttendanceRecordDto>())!.Status.Should().Be(AttendanceStatus.Late);

            // 5. Advance past S1 edit window (to S2Start + 10m = 10 days after S1Start)
            _clock.SetUtcNow(s2Start.AddMinutes(10));

            // Instructor is refused on S1 record -> 409 Attendance.EditWindowClosed
            var expiredPatch = await _client.PatchAsJsonAsync(
                $"/api/v1/instructor/attendance/{aliceS1RecordId}",
                new UpdateAttendanceRequest(AttendanceStatus.Excused, "Doctor note"));
            expiredPatch.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await expiredPatch.Content.ReadFromJsonAsync<ProblemDetails>())!.Title
                .Should().Be("Attendance.EditWindowClosed");

            // Admin override succeeds on S1 record
            AuthorizeAs(
                Guid.NewGuid(),
                "admin@eleven.academy",
                Roles.Admin,
                Permissions.AttendanceRead,
                Permissions.AttendanceOverride);
            var adminPatch = await _client.PatchAsJsonAsync(
                $"/api/v1/admin/attendance/{aliceS1RecordId}",
                new UpdateAttendanceRequest(AttendanceStatus.Excused, "Doctor note"));
            adminPatch.StatusCode.Should().Be(HttpStatusCode.OK);
            (await adminPatch.Content.ReadFromJsonAsync<AttendanceRecordDto>())!.Status
                .Should().Be(AttendanceStatus.Excused);

            // Instructor marks S2 full roster: Alice=Present, Bob=Absent
            AuthorizeAs(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.AttendanceMark);
            var s2Put = await _client.PutAsJsonAsync(
                $"/api/v1/instructor/sessions/{s2.Id}/attendance",
                new BulkMarkAttendanceRequest(
                [
                    new BulkAttendanceEntryRequest(alice.Id, AttendanceStatus.Present),
                    new BulkAttendanceEntryRequest(bob.Id, AttendanceStatus.Absent)
                ]));
            s2Put.StatusCode.Should().Be(HttpStatusCode.OK);

            // 6. Admin grid shows 2 trackable sessions and aligned cells
            AuthorizeAs(Guid.NewGuid(), "admin@eleven.academy", Roles.Admin, Permissions.AttendanceRead);
            var grid = await _client.GetFromJsonAsync<CohortAttendanceGridDto>(
                $"/api/v1/admin/cohorts/{cohortId}/attendance");
            grid!.Sessions.Select(s => s.Id).Should().ContainInOrder(s1.Id, s2.Id);
            grid.Students.Items.Select(s => s.StudentId).Should().ContainInOrder(alice.Id, bob.Id);
            grid.Students.Items[0].Cells.Select(c => c.Status)
                .Should().ContainInOrder(AttendanceStatus.Excused, AttendanceStatus.Present);
            grid.Students.Items[1].Cells.Select(c => c.Status)
                .Should().ContainInOrder(AttendanceStatus.Late, AttendanceStatus.Absent);

            // 7. Admin summary shows exact math:
            // Alice: P1 A0 L0 E1 -> 100.00; Bob: P0 A1 L1 E0 -> 50.00; Cohort: P1 A1 L1 E1 -> 66.67
            var summary = await _client.GetFromJsonAsync<CohortAttendanceSummaryDto>(
                $"/api/v1/admin/cohorts/{cohortId}/attendance/summary");
            summary!.Students.Items[0].Percentage.Should().Be(100.00m);
            summary.Students.Items[1].Percentage.Should().Be(50.00m);
            summary.Cohort.Counts.Should().Be(new AttendanceCounts(1, 1, 1, 1));
            summary.Cohort.Percentage.Should().Be(66.67m);

            // 8. Student endpoint shows matching data without notes
            AuthorizeAs(alice.Id, alice.Email!, Roles.Student);
            var aliceRes = await _client.GetAsync($"/api/v1/me/cohorts/{cohortId}/attendance");
            aliceRes.StatusCode.Should().Be(HttpStatusCode.OK);
            var aliceJson = await aliceRes.Content.ReadAsStringAsync();
            aliceJson.Should().NotContain("Doctor note");
            aliceJson.Should().NotContain("notes");
            var aliceDto = JsonSerializer.Deserialize<StudentCohortAttendanceDto>(
                aliceJson,
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
            aliceDto!.Items.Select(i => i.Status)
                .Should().ContainInOrder(AttendanceStatus.Excused, AttendanceStatus.Present);
            aliceDto.Summary.Should().Be(new StudentAttendanceSummaryBlockDto(1, 0, 0, 1, 100.00m));

            AuthorizeAs(bob.Id, bob.Email!, Roles.Student);
            var bobRes = await _client.GetAsync($"/api/v1/me/cohorts/{cohortId}/attendance");
            bobRes.StatusCode.Should().Be(HttpStatusCode.OK);
            var bobJson = await bobRes.Content.ReadAsStringAsync();
            bobJson.Should().NotContain("Arrived 15m late");
            bobJson.Should().NotContain("notes");
            var bobDto = JsonSerializer.Deserialize<StudentCohortAttendanceDto>(
                bobJson,
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
            bobDto!.Items.Select(i => i.Status)
                .Should().ContainInOrder(AttendanceStatus.Late, AttendanceStatus.Absent);
            bobDto.Summary.Should().Be(new StudentAttendanceSummaryBlockDto(0, 1, 1, 0, 50.00m));
        }
        finally
        {
            _clock.SetUtcNow(previousNow);
        }
    }

    [Fact]
    public async Task ConstantQueryCounts_GridSummaryRosterAndStudentEndpoints()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        // Small cohort: 1 student x 1 session
        var (smallCohortId, smallInstId, smallPlanId) = await SeedCohortAsync(db);
        var (smallStudent, _) = await AttendanceTestData.SeedActiveStudentEnrollmentAsync(db, smallCohortId, planId: smallPlanId);
        var smallSession = await AttendanceTestData.SeedLiveSessionAsync(
            db, smallCohortId, new DateTimeOffset(2026, 9, 1, 10, 0, 0, TimeSpan.Zero));
        await AttendanceTestData.SeedRecordAsync(db, smallSession.Id, smallStudent.Id, AttendanceStatus.Present);

        // Large cohort: 5 students x 5 sessions = 25 records
        var (bigCohortId, bigInstId, bigPlanId) = await SeedCohortAsync(db);
        var bigSessions = new List<Session>();
        for (var i = 0; i < 5; i++)
        {
            bigSessions.Add(await AttendanceTestData.SeedLiveSessionAsync(
                db, bigCohortId, new DateTimeOffset(2026, 9, 1 + i, 10, 0, 0, TimeSpan.Zero), title: $"S{i}"));
        }

        Guid bigStudentId = Guid.Empty;
        for (var i = 0; i < 5; i++)
        {
            var (st, _) = await AttendanceTestData.SeedActiveStudentEnrollmentAsync(db, bigCohortId, planId: bigPlanId);
            if (i == 0)
            {
                bigStudentId = st.Id;
            }
            foreach (var sess in bigSessions)
            {
                await AttendanceTestData.SeedRecordAsync(db, sess.Id, st.Id, AttendanceStatus.Present);
            }
        }

        var adminId = Guid.NewGuid();
        var counter = new EfSqlCommandCounter();
        using var sub = DiagnosticListener.AllListeners.Subscribe(counter);

        async Task<int> MeasureAsync(string url, Guid userId, string email, string role, params string[] perms)
        {
            AuthorizeAs(userId, email, role, perms);
            (await _client.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.OK); // warm up caches
            counter.Reset();
            (await _client.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.OK);
            return counter.Count;
        }

        // 1. Admin grid
        var gridSmall = await MeasureAsync($"/api/v1/admin/cohorts/{smallCohortId}/attendance", adminId, "a@e.a", Roles.Admin, Permissions.AttendanceRead);
        var gridBig = await MeasureAsync($"/api/v1/admin/cohorts/{bigCohortId}/attendance", adminId, "a@e.a", Roles.Admin, Permissions.AttendanceRead);
        gridBig.Should().Be(gridSmall);

        // 2. Admin summary
        var sumSmall = await MeasureAsync($"/api/v1/admin/cohorts/{smallCohortId}/attendance/summary", adminId, "a@e.a", Roles.Admin, Permissions.AttendanceRead);
        var sumBig = await MeasureAsync($"/api/v1/admin/cohorts/{bigCohortId}/attendance/summary", adminId, "a@e.a", Roles.Admin, Permissions.AttendanceRead);
        sumBig.Should().Be(sumSmall);

        // 3. Instructor roster
        var rosSmall = await MeasureAsync($"/api/v1/instructor/sessions/{smallSession.Id}/attendance", smallInstId, "i1@e.a", Roles.Instructor, Permissions.AttendanceMark);
        var rosBig = await MeasureAsync($"/api/v1/instructor/sessions/{bigSessions[0].Id}/attendance", bigInstId, "i2@e.a", Roles.Instructor, Permissions.AttendanceMark);
        rosBig.Should().Be(rosSmall);

        // 4. Student view
        var meSmall = await MeasureAsync($"/api/v1/me/cohorts/{smallCohortId}/attendance", smallStudent.Id, smallStudent.Email!, Roles.Student);
        var meBig = await MeasureAsync($"/api/v1/me/cohorts/{bigCohortId}/attendance", bigStudentId, "big@e.a", Roles.Student);
        meBig.Should().Be(meSmall);
    }

    [Fact]
    public async Task CleanDb_MigrationsApplyAndDoubleSeedingIsIdempotentWithM7GrantsOnce()
    {
        using var baseScope = _factory.Services.CreateScope();
        var baseDb = baseScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var builder = new SqlConnectionStringBuilder(baseDb.Database.GetConnectionString()!)
        {
            InitialCatalog = $"ElevenAcademy_M7Close_{Guid.NewGuid():N}"
        };

        using var ephemeralFactory = _factory.WithWebHostBuilder(webBuilder =>
            webBuilder.UseSetting("ConnectionStrings:Default", builder.ConnectionString));

        // Host startup applies migrations + first DbSeeder.SeedAsync
        using var _ = ephemeralFactory.CreateClient();
        using var scope = ephemeralFactory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<ElevenDbContext>();

        try
        {
            // Run DbSeeder a second time for idempotency
            await DbSeeder.SeedAsync(sp);

            var m7Codes = new[]
            {
                Permissions.AttendanceMark,
                Permissions.AttendanceRead,
                Permissions.AttendanceOverride
            };

            var m7Perms = await db.Permissions.Where(p => m7Codes.Contains(p.Code)).ToListAsync();
            m7Perms.Should().HaveCount(3);

            var adminRole = await db.Roles.FirstAsync(r => r.Name == Roles.Admin);
            var instructorRole = await db.Roles.FirstAsync(r => r.Name == Roles.Instructor);
            var studentRole = await db.Roles.FirstAsync(r => r.Name == Roles.Student);

            var m7PermIds = m7Perms.Select(p => p.Id).ToList();

            var adminGrants = await db.RolePermissions
                .Where(rp => rp.RoleId == adminRole.Id && m7PermIds.Contains(rp.PermissionId))
                .ToListAsync();
            adminGrants.Should().HaveCount(3);

            var instructorGrants = await db.RolePermissions
                .Where(rp => rp.RoleId == instructorRole.Id && m7PermIds.Contains(rp.PermissionId))
                .ToListAsync();
            instructorGrants.Should().HaveCount(1);

            var studentGrants = await db.RolePermissions
                .Where(rp => rp.RoleId == studentRole.Id && m7PermIds.Contains(rp.PermissionId))
                .ToListAsync();
            studentGrants.Should().BeEmpty();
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

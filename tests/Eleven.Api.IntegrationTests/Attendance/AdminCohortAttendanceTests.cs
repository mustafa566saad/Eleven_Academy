using System.Diagnostics;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Attendance.DTOs;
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
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Attendance;

[Collection("IntegrationTests")]
public class AdminCohortAttendanceTests(CustomWebApplicationFactory factory)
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

    private void AuthorizeAs(Guid userId, string email, string role, params string[] permissions)
    {
        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", BuildJwt(userId, email, role, permissions));
    }

    private static async Task<(Guid CohortId, Guid PlanId)> SeedCohortAndPlanAsync(ElevenDbContext db)
    {
        var course = await CatalogTestData.SeedCourseAsync(
            db,
            slug: $"att_grid_{Guid.NewGuid():N}",
            isPublished: false);
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"GRID_{Guid.NewGuid():N}");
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
        return (cohort.Id, plan.Id);
    }

    private static async Task<Guid> SeedStudentAsync(
        ElevenDbContext db,
        Guid cohortId,
        Guid planId,
        string firstName,
        string lastName,
        EnrollmentStatus status)
    {
        var student = await EnrollmentTestData.SeedStudentUserAsync(
            db,
            $"grid_{Guid.NewGuid():N}@eleven.academy");
        student.FirstName = firstName;
        student.LastName = lastName;
        await db.SaveChangesAsync();

        await EnrollmentTestData.SeedEnrollmentAsync(db, student.Id, cohortId, planId, status);
        return student.Id;
    }

    [Fact]
    public async Task GetGrid_ShapeAlignmentStatusesExclusionsAndPagination()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var (cohortId, planId) = await SeedCohortAndPlanAsync(db);

        // Students: Active, Suspended, Completed shown; Cancelled hidden; duplicate eligible enrollment stays distinct
        var amyId = await SeedStudentAsync(db, cohortId, planId, "Amy", "Active", EnrollmentStatus.Active);
        var bobId = await SeedStudentAsync(db, cohortId, planId, "Bob", "Suspended", EnrollmentStatus.Suspended);
        var calId = await SeedStudentAsync(db, cohortId, planId, "Cal", "Completed", EnrollmentStatus.Completed);
        await EnrollmentTestData.SeedEnrollmentAsync(db, amyId, cohortId, planId, EnrollmentStatus.Completed); // distinct check
        var danId = await SeedStudentAsync(db, cohortId, planId, "Dan", "Cancelled", EnrollmentStatus.Cancelled);

        // Sessions: 2 trackable (Live + InPerson out of order), 1 Recorded (excluded), 1 soft-deleted Live (excluded)
        var t1 = new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);
        var t2 = new DateTimeOffset(2026, 6, 5, 10, 0, 0, TimeSpan.Zero);
        var t3 = new DateTimeOffset(2026, 6, 10, 10, 0, 0, TimeSpan.Zero);

        var s2 = await AttendanceTestData.SeedInPersonSessionAsync(db, cohortId, t2, title: "S2 InPerson");
        var s1 = await AttendanceTestData.SeedLiveSessionAsync(db, cohortId, t1, title: "S1 Live");
        _ = await AttendanceTestData.SeedRecordedSessionAsync(db, cohortId, t3, title: "Recorded Excluded");
        var deletedSession = await AttendanceTestData.SeedLiveSessionAsync(db, cohortId, t3, title: "Deleted Excluded");
        deletedSession.IsDeleted = true;
        deletedSession.DeletedAt = t3;
        await db.SaveChangesAsync();

        // Attendance: Amy marked on S1 only (S2 unmarked); Bob marked on S2; Dan has a record even though Cancelled
        var rAmyS1 = await AttendanceTestData.SeedRecordAsync(db, s1.Id, amyId, AttendanceStatus.Present, "On time");
        var rBobS2 = await AttendanceTestData.SeedRecordAsync(db, s2.Id, bobId, AttendanceStatus.Absent, "No show");
        await AttendanceTestData.SeedRecordAsync(db, s1.Id, danId, AttendanceStatus.Late);

        AuthorizeAs(Guid.NewGuid(), "admin@eleven.academy", Roles.Admin, Permissions.AttendanceRead);

        // 1. Full grid check
        var res = await _client.GetAsync($"/api/v1/admin/cohorts/{cohortId}/attendance");
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var grid = await res.Content.ReadFromJsonAsync<CohortAttendanceGridDto>();
        grid.Should().NotBeNull();
        grid!.CohortId.Should().Be(cohortId);

        // Sessions ordered by StartsAt; Recorded & soft-deleted excluded
        grid.Sessions.Select(s => s.Id).Should().ContainInOrder(s1.Id, s2.Id);
        grid.Sessions.Should().HaveCount(2);

        // Students distinct Active/Suspended/Completed ordered by name; Cancelled excluded
        grid.Students.TotalCount.Should().Be(3);
        grid.Students.Items.Select(s => s.StudentId).Should().ContainInOrder(amyId, bobId, calId);

        var amyRow = grid.Students.Items[0];
        amyRow.Cells.Select(c => c.SessionId).Should().ContainInOrder(s1.Id, s2.Id);
        amyRow.Cells[0].RecordId.Should().Be(rAmyS1.Id);
        amyRow.Cells[0].Status.Should().Be(AttendanceStatus.Present);
        amyRow.Cells[0].Notes.Should().Be("On time");
        amyRow.Cells[1].SessionId.Should().Be(s2.Id);
        amyRow.Cells[1].RecordId.Should().BeNull();
        amyRow.Cells[1].Status.Should().BeNull();
        amyRow.Cells[1].Notes.Should().BeNull();

        var bobRow = grid.Students.Items[1];
        bobRow.Cells[0].RecordId.Should().BeNull();
        bobRow.Cells[1].RecordId.Should().Be(rBobS2.Id);
        bobRow.Cells[1].Status.Should().Be(AttendanceStatus.Absent);

        // 2. Date range filter (from/to on StartsAt)
        var fromStr = Uri.EscapeDataString(t2.ToString("O"));
        var toStr = Uri.EscapeDataString(t2.ToString("O"));
        var filteredRes = await _client.GetAsync($"/api/v1/admin/cohorts/{cohortId}/attendance?from={fromStr}&to={toStr}");
        filteredRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var filteredGrid = await filteredRes.Content.ReadFromJsonAsync<CohortAttendanceGridDto>();
        filteredGrid!.Sessions.Select(s => s.Id).Should().Equal(s2.Id);
        filteredGrid.Students.Items[0].Cells.Should().HaveCount(1);
        filteredGrid.Students.Items[1].Cells[0].RecordId.Should().Be(rBobS2.Id);

        // 3. Pagination (page=2, pageSize=2 -> Cal)
        var page2Res = await _client.GetAsync($"/api/v1/admin/cohorts/{cohortId}/attendance?page=2&pageSize=2");
        page2Res.StatusCode.Should().Be(HttpStatusCode.OK);
        var page2Grid = await page2Res.Content.ReadFromJsonAsync<CohortAttendanceGridDto>();
        page2Grid!.Students.Page.Should().Be(2);
        page2Grid.Students.PageSize.Should().Be(2);
        page2Grid.Students.TotalCount.Should().Be(3);
        page2Grid.Students.Items.Select(s => s.StudentId).Should().Equal(calId);
    }

    [Fact]
    public async Task GetGrid_QueryCountConstantAsRowsGrow()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        // Small cohort: 1 student x 1 session
        var (smallCohortId, smallPlanId) = await SeedCohortAndPlanAsync(db);
        var sSmall = await AttendanceTestData.SeedLiveSessionAsync(
            db, smallCohortId, new DateTimeOffset(2026, 9, 1, 10, 0, 0, TimeSpan.Zero));
        var stSmall = await SeedStudentAsync(db, smallCohortId, smallPlanId, "Small", "One", EnrollmentStatus.Active);
        await AttendanceTestData.SeedRecordAsync(db, sSmall.Id, stSmall, AttendanceStatus.Present);

        // Larger cohort: 5 students x 5 sessions = 25 records
        var (bigCohortId, bigPlanId) = await SeedCohortAndPlanAsync(db);
        var bigSessions = new List<Session>();
        for (var i = 0; i < 5; i++)
        {
            bigSessions.Add(await AttendanceTestData.SeedLiveSessionAsync(
                db,
                bigCohortId,
                new DateTimeOffset(2026, 9, 1 + i, 10, 0, 0, TimeSpan.Zero),
                title: $"Big S{i}"));
        }

        for (var i = 0; i < 5; i++)
        {
            var stId = await SeedStudentAsync(db, bigCohortId, bigPlanId, $"Student{i}", "Big", EnrollmentStatus.Active);
            foreach (var sess in bigSessions)
            {
                await AttendanceTestData.SeedRecordAsync(db, sess.Id, stId, AttendanceStatus.Present);
            }
        }

        var adminId = Guid.NewGuid();
        AuthorizeAs(adminId, "admin@eleven.academy", Roles.Admin, Permissions.AttendanceRead);

        // Warm up caches
        (await _client.GetAsync($"/api/v1/admin/cohorts/{smallCohortId}/attendance")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await _client.GetAsync($"/api/v1/admin/cohorts/{bigCohortId}/attendance")).StatusCode.Should().Be(HttpStatusCode.OK);

        var counter = new EfSqlCommandCounter();
        using var sub = DiagnosticListener.AllListeners.Subscribe(counter);

        counter.Reset();
        var resSmall = await _client.GetAsync($"/api/v1/admin/cohorts/{smallCohortId}/attendance");
        resSmall.StatusCode.Should().Be(HttpStatusCode.OK);
        var countSmall = counter.Count;

        counter.Reset();
        var resBig = await _client.GetAsync($"/api/v1/admin/cohorts/{bigCohortId}/attendance");
        resBig.StatusCode.Should().Be(HttpStatusCode.OK);
        var gridBig = await resBig.Content.ReadFromJsonAsync<CohortAttendanceGridDto>();
        gridBig!.Students.Items.Should().HaveCount(5);
        gridBig.Sessions.Should().HaveCount(5);
        var countBig = counter.Count;

        countBig.Should().Be(countSmall);
    }

    [Fact]
    public async Task GetGrid_TooManySessionsAndAuthAndNotFoundChecks()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var (cohortId, _) = await SeedCohortAndPlanAsync(db);

        // Seed 201 live sessions -> without from/to returns 409 Attendance.TooManySessions
        var baseStart = new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero);
        for (var i = 0; i < 201; i++)
        {
            db.Sessions.Add(new Session
            {
                Id = Guid.NewGuid(),
                CohortId = cohortId,
                Title = $"Session {i}",
                Type = SessionType.Live,
                StartsAt = baseStart.AddHours(i),
                EndsAt = baseStart.AddHours(i + 1),
                DisplayOrder = i + 1,
                CreatedAt = DateTimeOffset.UtcNow
            });
        }
        await db.SaveChangesAsync();

        // 1. Anonymous -> 401
        _client.DefaultRequestHeaders.Authorization = null;
        (await _client.GetAsync($"/api/v1/admin/cohorts/{cohortId}/attendance"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // 2. Instructor with only attendance.mark -> 403
        AuthorizeAs(Guid.NewGuid(), "inst@eleven.academy", Roles.Instructor, Permissions.AttendanceMark);
        (await _client.GetAsync($"/api/v1/admin/cohorts/{cohortId}/attendance"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 3. Unknown cohort -> 404
        AuthorizeAs(Guid.NewGuid(), "admin@eleven.academy", Roles.Admin, Permissions.AttendanceRead);
        (await _client.GetAsync($"/api/v1/admin/cohorts/{Guid.NewGuid()}/attendance"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);

        // 4. > 200 sessions -> 409 Attendance.TooManySessions
        var tooManyRes = await _client.GetAsync($"/api/v1/admin/cohorts/{cohortId}/attendance");
        tooManyRes.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await tooManyRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title
            .Should().Be("Attendance.TooManySessions");

        // 5. Narrowing with from/to works -> 200
        var fromStr = Uri.EscapeDataString(baseStart.ToString("O"));
        var toStr = Uri.EscapeDataString(baseStart.AddHours(9).ToString("O"));
        var narrowedRes = await _client.GetAsync($"/api/v1/admin/cohorts/{cohortId}/attendance?from={fromStr}&to={toStr}");
        narrowedRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var narrowedGrid = await narrowedRes.Content.ReadFromJsonAsync<CohortAttendanceGridDto>();
        narrowedGrid!.Sessions.Should().HaveCount(10);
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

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
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Attendance;

[Collection("IntegrationTests")]
public class AdminCohortAttendanceSummaryTests(CustomWebApplicationFactory factory)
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
            slug: $"att_sum_{Guid.NewGuid():N}",
            isPublished: false);
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"SUM_{Guid.NewGuid():N}");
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
            $"sum_{Guid.NewGuid():N}@eleven.academy");
        student.FirstName = firstName;
        student.LastName = lastName;
        await db.SaveChangesAsync();

        await EnrollmentTestData.SeedEnrollmentAsync(db, student.Id, cohortId, planId, status);
        return student.Id;
    }

    [Fact]
    public async Task GetSummary_MathDateFilterExclusionsSortingAndPagination()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var (cohortId, planId) = await SeedCohortAndPlanAsync(db);

        // 3 included students + 1 Cancelled excluded
        var s1Id = await SeedStudentAsync(db, cohortId, planId, "Alice", "S1", EnrollmentStatus.Active);
        var s2Id = await SeedStudentAsync(db, cohortId, planId, "Bella", "S2", EnrollmentStatus.Suspended);
        var s3Id = await SeedStudentAsync(db, cohortId, planId, "Clara", "S3", EnrollmentStatus.Completed);
        var cancelledId = await SeedStudentAsync(db, cohortId, planId, "Dina", "Cancelled", EnrollmentStatus.Cancelled);

        // 4 trackable sessions + 1 Recorded session (excluded)
        var d1 = new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);
        var d2 = new DateTimeOffset(2026, 6, 5, 10, 0, 0, TimeSpan.Zero);
        var d3 = new DateTimeOffset(2026, 6, 10, 10, 0, 0, TimeSpan.Zero);
        var d4 = new DateTimeOffset(2026, 6, 15, 10, 0, 0, TimeSpan.Zero);

        var sess1 = await AttendanceTestData.SeedLiveSessionAsync(db, cohortId, d1, title: "S1");
        var sess2 = await AttendanceTestData.SeedLiveSessionAsync(db, cohortId, d2, title: "S2");
        var sess3 = await AttendanceTestData.SeedInPersonSessionAsync(db, cohortId, d3, title: "S3");
        var sess4 = await AttendanceTestData.SeedLiveSessionAsync(db, cohortId, d4, title: "S4");
        var recorded = await AttendanceTestData.SeedRecordedSessionAsync(db, cohortId, d2, title: "Recorded");

        // S1: P, P, L, A -> 75.00
        await AttendanceTestData.SeedRecordAsync(db, sess1.Id, s1Id, AttendanceStatus.Present);
        await AttendanceTestData.SeedRecordAsync(db, sess2.Id, s1Id, AttendanceStatus.Present);
        await AttendanceTestData.SeedRecordAsync(db, sess3.Id, s1Id, AttendanceStatus.Late);
        await AttendanceTestData.SeedRecordAsync(db, sess4.Id, s1Id, AttendanceStatus.Absent);

        // S2: P, E, E, A -> 50.00
        await AttendanceTestData.SeedRecordAsync(db, sess1.Id, s2Id, AttendanceStatus.Present);
        await AttendanceTestData.SeedRecordAsync(db, sess2.Id, s2Id, AttendanceStatus.Excused);
        await AttendanceTestData.SeedRecordAsync(db, sess3.Id, s2Id, AttendanceStatus.Excused);
        await AttendanceTestData.SeedRecordAsync(db, sess4.Id, s2Id, AttendanceStatus.Absent);

        // S3: all E (1 Excused record) -> null; cohort aggregate = P3 L1 A2 E3 -> 66.67
        await AttendanceTestData.SeedRecordAsync(db, sess1.Id, s3Id, AttendanceStatus.Excused);

        // Noise that must be excluded: Cancelled student's records & Recorded session's records
        await AttendanceTestData.SeedRecordAsync(db, sess1.Id, cancelledId, AttendanceStatus.Absent);
        await AttendanceTestData.SeedRecordAsync(db, recorded.Id, s1Id, AttendanceStatus.Absent);

        AuthorizeAs(Guid.NewGuid(), "admin@eleven.academy", Roles.Admin, Permissions.AttendanceRead);

        // 1. Default summary (sort=name)
        var res = await _client.GetAsync($"/api/v1/admin/cohorts/{cohortId}/attendance/summary");
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var dto = await res.Content.ReadFromJsonAsync<CohortAttendanceSummaryDto>();
        dto.Should().NotBeNull();
        dto!.Students.TotalCount.Should().Be(3);
        dto.Students.Items.Select(x => x.StudentId).Should().ContainInOrder(s1Id, s2Id, s3Id);

        dto.Students.Items[0].Should().BeEquivalentTo(new StudentAttendanceSummaryDto(s1Id, "Alice S1", 2, 1, 1, 0, 4, 75.00m));
        dto.Students.Items[1].Should().BeEquivalentTo(new StudentAttendanceSummaryDto(s2Id, "Bella S2", 1, 1, 0, 2, 4, 50.00m));
        dto.Students.Items[2].Should().BeEquivalentTo(new StudentAttendanceSummaryDto(s3Id, "Clara S3", 0, 0, 0, 1, 1, null));

        dto.Cohort.Counts.Should().Be(new AttendanceCounts(3, 2, 1, 3));
        dto.Cohort.Percentage.Should().Be(66.67m);

        // 2. Sort by percentage with null last
        var sortedRes = await _client.GetAsync($"/api/v1/admin/cohorts/{cohortId}/attendance/summary?sort=percentage");
        sortedRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var sortedDto = await sortedRes.Content.ReadFromJsonAsync<CohortAttendanceSummaryDto>();
        sortedDto!.Students.Items.Select(x => x.StudentId).Should().ContainInOrder(s2Id, s1Id, s3Id);
        sortedDto.Students.Items[2].Percentage.Should().BeNull();

        // 3. Pagination keeps cohort block unchanged
        var pageRes = await _client.GetAsync($"/api/v1/admin/cohorts/{cohortId}/attendance/summary?page=2&pageSize=2");
        pageRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var pageDto = await pageRes.Content.ReadFromJsonAsync<CohortAttendanceSummaryDto>();
        pageDto!.Students.Items.Select(x => x.StudentId).Should().Equal(s3Id);
        pageDto.Cohort.Counts.Should().Be(new AttendanceCounts(3, 2, 1, 3));
        pageDto.Cohort.Percentage.Should().Be(66.67m);

        // 4. Date range filter (d3..d4: S1 has L+A -> 50.00; S2 has E+A -> 0.00; S3 has zeros & null)
        var fromStr = Uri.EscapeDataString(d3.ToString("O"));
        var toStr = Uri.EscapeDataString(d4.ToString("O"));
        var rangeRes = await _client.GetAsync(
            $"/api/v1/admin/cohorts/{cohortId}/attendance/summary?from={fromStr}&to={toStr}");
        rangeRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var rangeDto = await rangeRes.Content.ReadFromJsonAsync<CohortAttendanceSummaryDto>();
        rangeDto!.Students.Items[0].Percentage.Should().Be(50.00m);
        rangeDto.Students.Items[1].Percentage.Should().Be(0.00m);
        rangeDto.Students.Items[2].Total.Should().Be(0);
        rangeDto.Students.Items[2].Percentage.Should().BeNull();
        // Cohort in [d3, d4]: P=0, L=1, A=2, E=1 -> 1 / 3 = 33.33
        rangeDto.Cohort.Counts.Should().Be(new AttendanceCounts(0, 2, 1, 1));
        rangeDto.Cohort.Percentage.Should().Be(33.33m);
    }

    [Fact]
    public async Task GetSummary_QueryCountConstantAndAuthGuards()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var (smallCohortId, smallPlanId) = await SeedCohortAndPlanAsync(db);
        var smallSess = await AttendanceTestData.SeedLiveSessionAsync(
            db, smallCohortId, new DateTimeOffset(2026, 11, 1, 10, 0, 0, TimeSpan.Zero));
        var smallSt = await SeedStudentAsync(db, smallCohortId, smallPlanId, "Small", "One", EnrollmentStatus.Active);
        await AttendanceTestData.SeedRecordAsync(db, smallSess.Id, smallSt, AttendanceStatus.Present);

        var (bigCohortId, bigPlanId) = await SeedCohortAndPlanAsync(db);
        var bigSessions = new List<Session>();
        for (var i = 0; i < 5; i++)
        {
            bigSessions.Add(await AttendanceTestData.SeedLiveSessionAsync(
                db, bigCohortId, new DateTimeOffset(2026, 11, 1 + i, 10, 0, 0, TimeSpan.Zero)));
        }

        for (var i = 0; i < 5; i++)
        {
            var stId = await SeedStudentAsync(db, bigCohortId, bigPlanId, $"Big{i}", "Student", EnrollmentStatus.Active);
            foreach (var sess in bigSessions)
            {
                await AttendanceTestData.SeedRecordAsync(db, sess.Id, stId, AttendanceStatus.Present);
            }
        }

        // Anonymous -> 401
        _client.DefaultRequestHeaders.Authorization = null;
        (await _client.GetAsync($"/api/v1/admin/cohorts/{smallCohortId}/attendance/summary"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // Instructor without attendance.read -> 403
        AuthorizeAs(Guid.NewGuid(), "inst@eleven.academy", Roles.Instructor, Permissions.AttendanceMark);
        (await _client.GetAsync($"/api/v1/admin/cohorts/{smallCohortId}/attendance/summary"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Admin unknown cohort -> 404
        AuthorizeAs(Guid.NewGuid(), "admin@eleven.academy", Roles.Admin, Permissions.AttendanceRead);
        (await _client.GetAsync($"/api/v1/admin/cohorts/{Guid.NewGuid()}/attendance/summary"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Warm up caches and measure query counts
        (await _client.GetAsync($"/api/v1/admin/cohorts/{smallCohortId}/attendance/summary")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await _client.GetAsync($"/api/v1/admin/cohorts/{bigCohortId}/attendance/summary")).StatusCode.Should().Be(HttpStatusCode.OK);

        var counter = new EfSqlCommandCounter();
        using var sub = DiagnosticListener.AllListeners.Subscribe(counter);

        counter.Reset();
        var resSmall = await _client.GetAsync($"/api/v1/admin/cohorts/{smallCohortId}/attendance/summary");
        resSmall.StatusCode.Should().Be(HttpStatusCode.OK);
        var countSmall = counter.Count;

        counter.Reset();
        var resBig = await _client.GetAsync($"/api/v1/admin/cohorts/{bigCohortId}/attendance/summary");
        resBig.StatusCode.Should().Be(HttpStatusCode.OK);
        var countBig = counter.Count;

        countBig.Should().Be(countSmall);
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

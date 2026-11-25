using System.Diagnostics;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Application.Reports.DTOs;
using Eleven.Domain.Attendance;
using Eleven.Domain.Constants;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Enums;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Reports;

[Collection("IntegrationTests")]
public class ReportsEndToEndTests(CustomWebApplicationFactory factory)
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

    private void AuthorizeAsAdmin()
    {
        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue(
                "Bearer",
                BuildJwt(Guid.NewGuid(), "e2e_admin@eleven.academy", Roles.Admin, Permissions.ReportsView));
    }

    private static async Task ResetReportingStateAsync(ElevenDbContext db)
    {
        await db.AttendanceRecords.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.PaymentAllocations.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Payments.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Installments.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.DiscountRedemptions.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Enrollments.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Cohorts.IgnoreQueryFilters()
            .Where(c => c.Status == CohortStatus.Open || c.Status == CohortStatus.InProgress)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, CohortStatus.Draft));
    }

    [Fact]
    public async Task AllFiveReports_UnifiedDataset_CrossVerifyExactConsistency()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        await ResetReportingStateAsync(db);

        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        var academyOpts = scope.ServiceProvider.GetRequiredService<IOptions<AcademyOptions>>();
        var today = AcademyDate.Today(clock.UtcNowOffset, academyOpts.Value.GetTimeZoneInfo());

        // 2 courses, 2 active cohorts (Open, InProgress)
        var c1 = await ReportsTestData.SeedCourseAsync(db, $"e2e_c1_{Guid.NewGuid():N}", "Full-Stack .NET", "فول ستاك دوت نت");
        var c2 = await ReportsTestData.SeedCourseAsync(db, $"e2e_c2_{Guid.NewGuid():N}", null, "هندسة البيانات");

        var coh1 = await ReportsTestData.SeedCohortAsync(db, c1.Id, "E2E-1", CohortStatus.Open, capacity: 4, enrolledCount: 2);
        var coh2 = await ReportsTestData.SeedCohortAsync(db, c2.Id, "E2E-2", CohortStatus.InProgress, capacity: 5, enrolledCount: 1);

        var p1 = await ReportsTestData.SeedPricingPlanAsync(db, c1.Id, 1000m);
        var p2 = await ReportsTestData.SeedPricingPlanAsync(db, c2.Id, 800m);

        // 4 students with mixed statuses
        var s1 = await ReportsTestData.SeedStudentAsync(db, $"e2e_s1_{Guid.NewGuid():N}@e.a", "Omar", "Ali", "+201000000011");
        var s2 = await ReportsTestData.SeedStudentAsync(db, $"e2e_s2_{Guid.NewGuid():N}@e.a", "Mona", "Sami", "+201000000022");
        var s3 = await ReportsTestData.SeedStudentAsync(db, $"e2e_s3_{Guid.NewGuid():N}@e.a", "Tarek", "Adel", "+201000000033");
        var s4 = await ReportsTestData.SeedStudentAsync(db, $"e2e_s4_{Guid.NewGuid():N}@e.a", "Laila", "Nour", "+201000000044");

        var janDate = new DateTimeOffset(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);
        var febDate = new DateTimeOffset(2026, 2, 10, 10, 0, 0, TimeSpan.Zero);

        // s1 Active in coh1, s2 Active in coh1, s3 Suspended in coh2, s4 Completed in coh2 + Cancelled in coh1
        var e1 = await ReportsTestData.SeedEnrollmentAsync(db, s1.Id, coh1.Id, p1.Id, EnrollmentStatus.Active, janDate);
        var e2 = await ReportsTestData.SeedEnrollmentAsync(db, s2.Id, coh1.Id, p1.Id, EnrollmentStatus.Active, febDate);
        var e3 = await ReportsTestData.SeedEnrollmentAsync(db, s3.Id, coh2.Id, p2.Id, EnrollmentStatus.Suspended, febDate);
        var e4 = await ReportsTestData.SeedEnrollmentAsync(db, s4.Id, coh2.Id, p2.Id, EnrollmentStatus.Completed, janDate);
        var e5Cancelled = await ReportsTestData.SeedEnrollmentAsync(db, s4.Id, coh1.Id, p1.Id, EnrollmentStatus.Cancelled, janDate);

        // Payments across 2 months: Completed 500 (Jan) + 300.50 (Feb) + 200 (Feb) = 1000.50; Refunded 400 (excluded)
        await ReportsTestData.SeedPaymentAsync(db, e1.Id, 500.00m, janDate, PaymentStatus.Completed);
        await ReportsTestData.SeedPaymentAsync(db, e2.Id, 300.50m, febDate, PaymentStatus.Completed);
        await ReportsTestData.SeedPaymentAsync(db, e4.Id, 200.00m, febDate.AddDays(2), PaymentStatus.Completed);
        await ReportsTestData.SeedPaymentAsync(db, e3.Id, 400.00m, febDate.AddDays(3), PaymentStatus.Refunded);

        // Installments:
        // e1: 500 paid + 500 overdue (today - 7) -> remaining 500, overdue
        await ReportsTestData.SeedInstallmentAsync(db, e1.Id, 1, today.AddDays(-30), 500m, 500m, InstallmentStatus.Paid);
        await ReportsTestData.SeedInstallmentAsync(db, e1.Id, 2, today.AddDays(-7), 500m, 0m, InstallmentStatus.Pending);
        // e2: 300.50 paid + 699.50 future (today + 15) -> remaining 699.50, not overdue
        await ReportsTestData.SeedInstallmentAsync(db, e2.Id, 1, today.AddDays(-10), 300.50m, 300.50m, InstallmentStatus.Paid);
        await ReportsTestData.SeedInstallmentAsync(db, e2.Id, 2, today.AddDays(15), 699.50m, 0m, InstallmentStatus.Pending);
        // e3 (Suspended): 400 overdue (today - 4, paid 100 -> remaining 300, overdue) + 400 waived (excluded)
        await ReportsTestData.SeedInstallmentAsync(db, e3.Id, 1, today.AddDays(-4), 400m, 100m, InstallmentStatus.Overdue);
        await ReportsTestData.SeedInstallmentAsync(db, e3.Id, 2, today.AddDays(-2), 400m, 0m, InstallmentStatus.Waived);
        // e5Cancelled: unpaid overdue (excluded)
        await ReportsTestData.SeedInstallmentAsync(db, e5Cancelled.Id, 1, today.AddDays(-20), 1000m, 0m, InstallmentStatus.Pending);

        // Attendance: Live + InPerson + Recorded (excluded); Cancelled student record (excluded)
        var sessLive = await ReportsTestData.SeedSessionAsync(db, coh1.Id, SessionType.Live, febDate);
        var sessInPerson = await ReportsTestData.SeedSessionAsync(db, coh1.Id, SessionType.InPerson, febDate.AddDays(1));
        var sessRecorded = await ReportsTestData.SeedSessionAsync(db, coh1.Id, SessionType.Recorded, febDate.AddDays(2));

        await ReportsTestData.SeedAttendanceAsync(db, sessLive.Id, s1.Id, AttendanceStatus.Present);
        await ReportsTestData.SeedAttendanceAsync(db, sessInPerson.Id, s1.Id, AttendanceStatus.Late);
        await ReportsTestData.SeedAttendanceAsync(db, sessLive.Id, s2.Id, AttendanceStatus.Absent);
        await ReportsTestData.SeedAttendanceAsync(db, sessInPerson.Id, s2.Id, AttendanceStatus.Excused);
        await ReportsTestData.SeedAttendanceAsync(db, sessRecorded.Id, s1.Id, AttendanceStatus.Absent); // excluded
        await ReportsTestData.SeedAttendanceAsync(db, sessLive.Id, s4.Id, AttendanceStatus.Present); // excluded (Cancelled in coh1)

        AuthorizeAsAdmin();

        var dashboard = await _client.GetFromJsonAsync<AdminDashboardResponse>("/api/v1/admin/dashboard?lang=en");
        var revenue = await _client.GetFromJsonAsync<RevenueReportResponse>(
            "/api/v1/admin/reports/revenue?from=2026-01-01&to=2026-02-28&groupBy=month");
        var enrollments = await _client.GetFromJsonAsync<EnrollmentsReportResponse>("/api/v1/admin/reports/enrollments?lang=en");
        var attendance = await _client.GetFromJsonAsync<AttendanceReportResponse>("/api/v1/admin/reports/attendance?lang=en");
        var overdue = await _client.GetFromJsonAsync<OverdueReportResponse>("/api/v1/admin/reports/overdue");

        dashboard.Should().NotBeNull();
        revenue.Should().NotBeNull();
        enrollments.Should().NotBeNull();
        attendance.Should().NotBeNull();
        overdue.Should().NotBeNull();

        // Cross-endpoint consistency checks
        dashboard!.TotalRevenueCollected.Should().Be(1000.50m);
        revenue!.TotalRevenue.Should().Be(dashboard.TotalRevenueCollected);
        revenue.Periods.Sum(p => p.Revenue).Should().Be(dashboard.TotalRevenueCollected);
        revenue.PaymentCount.Should().Be(3);

        dashboard.ActiveStudentCount.Should().Be(2);
        dashboard.ActiveEnrollmentCount.Should().Be(2);
        enrollments!.StatusBreakdown.Active.Should().Be(dashboard.ActiveEnrollmentCount);
        enrollments.TotalEnrollments.Should().Be(5);
        enrollments.StatusBreakdown.Should().Be(new EnrollmentStatusCountsDto(2, 1, 1, 1, 5));

        dashboard.OutstandingBalance.Should().Be(1499.50m); // 500 + 699.50 + 300
        dashboard.OverdueInstallmentCount.Should().Be(2);
        overdue!.TotalCount.Should().Be(dashboard.OverdueInstallmentCount);
        overdue.TotalOverdueAmount.Should().Be(800.00m); // 500 + 300

        // Attendance: P=1, L=1, A=1, E=1 => (1+1)/3 = 66.67%
        attendance!.Overall.Should().Be(new AttendanceMetricsDto(1, 1, 1, 1, 66.67m));
        attendance.Cohorts.Should().ContainSingle();
        attendance.Cohorts[0].AttendancePercentage.Should().Be(66.67m);
    }

    [Fact]
    public async Task AllFiveReports_ConstantSqlQueryCount_NoNPlusOne()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        await ResetReportingStateAsync(db);

        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        var academyOpts = scope.ServiceProvider.GetRequiredService<IOptions<AcademyOptions>>();
        var today = AcademyDate.Today(clock.UtcNowOffset, academyOpts.Value.GetTimeZoneInfo());

        async Task SeedCohortBatchAsync(int batchIndex)
        {
            var c = await ReportsTestData.SeedCourseAsync(db, $"qc_c_{batchIndex}_{Guid.NewGuid():N}", $"Course {batchIndex}", $"دورة {batchIndex}");
            var coh = await ReportsTestData.SeedCohortAsync(db, c.Id, $"QC-{batchIndex}-{Guid.NewGuid():N}"[..16], CohortStatus.Open, 20, 2);
            var plan = await ReportsTestData.SeedPricingPlanAsync(db, c.Id, 1000m);
            var sess = await ReportsTestData.SeedSessionAsync(db, coh.Id, SessionType.Live, new DateTimeOffset(2026, 2, 15, 10, 0, 0, TimeSpan.Zero));

            for (var i = 0; i < 2; i++)
            {
                var st = await ReportsTestData.SeedStudentAsync(db, $"qc_{batchIndex}_{i}_{Guid.NewGuid():N}@e.a");
                var enr = await ReportsTestData.SeedEnrollmentAsync(db, st.Id, coh.Id, plan.Id, EnrollmentStatus.Active, new DateTimeOffset(2026, 2, 10, 10, 0, 0, TimeSpan.Zero));
                await ReportsTestData.SeedPaymentAsync(db, enr.Id, 250m, new DateTimeOffset(2026, 2, 12, 10, 0, 0, TimeSpan.Zero), PaymentStatus.Completed);
                await ReportsTestData.SeedInstallmentAsync(db, enr.Id, 1, today.AddDays(-5 - i), 500m, 0m, InstallmentStatus.Pending);
                await ReportsTestData.SeedAttendanceAsync(db, sess.Id, st.Id, i == 0 ? AttendanceStatus.Present : AttendanceStatus.Absent);
            }
        }

        // Seed 1 batch (small dataset)
        await SeedCohortBatchAsync(1);
        AuthorizeAsAdmin();

        var urls = new[]
        {
            "/api/v1/admin/dashboard",
            "/api/v1/admin/reports/revenue?from=2026-01-01&to=2026-03-31&groupBy=month",
            "/api/v1/admin/reports/enrollments",
            "/api/v1/admin/reports/attendance",
            "/api/v1/admin/reports/overdue"
        };

        // Warm up EF model/query cache once
        foreach (var url in urls)
        {
            (await _client.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        var smallCounts = new Dictionary<string, int>();
        foreach (var url in urls)
        {
            smallCounts[url] = await MeasureSqlQueriesAsync(() => _client.GetAsync(url));
        }

        // Seed 3 more batches (4x cohorts, students, enrollments, payments, installments, attendance)
        await SeedCohortBatchAsync(2);
        await SeedCohortBatchAsync(3);
        await SeedCohortBatchAsync(4);

        foreach (var url in urls)
        {
            var largeCount = await MeasureSqlQueriesAsync(() => _client.GetAsync(url));
            largeCount.Should().Be(smallCounts[url], $"endpoint {url} must execute a constant number of SQL queries");
        }
    }

    [Fact]
    public async Task CleanDatabase_MigrationsAndDoubleSeed_AreIdempotent()
    {
        await DbSeeder.SeedAsync(_factory.Services);
        await DbSeeder.SeedAsync(_factory.Services);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var reportPermCount = await db.Permissions.CountAsync(p => p.Code == Permissions.ReportsView);
        reportPermCount.Should().Be(1);

        var permId = await db.Permissions
            .Where(p => p.Code == Permissions.ReportsView)
            .Select(p => p.Id)
            .SingleAsync();

        var roleNames = await (
            from rp in db.RolePermissions
            join r in db.Roles on rp.RoleId equals r.Id
            where rp.PermissionId == permId
            select r.Name
        ).ToListAsync();

        roleNames.Should().Contain(Roles.Admin);
        roleNames.Should().Contain(Roles.SuperAdmin);
        roleNames.Count(r => r == Roles.Admin).Should().Be(1);
        roleNames.Count(r => r == Roles.SuperAdmin).Should().Be(1);
    }

    private static async Task<int> MeasureSqlQueriesAsync(Func<Task<HttpResponseMessage>> action)
    {
        var count = 0;
        using var sub = DiagnosticListener.AllListeners.Subscribe(new EfCoreListenerObserver(() => Interlocked.Increment(ref count)));
        var response = await action();
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return count;
    }

    private sealed class EfCoreListenerObserver(Action onCommand) : IObserver<DiagnosticListener>, IDisposable
    {
        private readonly List<IDisposable> _subscriptions = [];

        public void OnNext(DiagnosticListener listener)
        {
            if (listener.Name == "Microsoft.EntityFrameworkCore")
            {
                _subscriptions.Add(listener.Subscribe(new CommandObserver(onCommand)));
            }
        }

        public void OnError(Exception error) { }
        public void OnCompleted() { }

        public void Dispose()
        {
            foreach (var sub in _subscriptions)
            {
                sub.Dispose();
            }
        }
    }

    private sealed class CommandObserver(Action onCommand) : IObserver<KeyValuePair<string, object?>>
    {
        public void OnNext(KeyValuePair<string, object?> value)
        {
            if (value.Key == "Microsoft.EntityFrameworkCore.Database.Command.CommandExecuting")
            {
                onCommand();
            }
        }

        public void OnError(Exception error) { }
        public void OnCompleted() { }
    }
}

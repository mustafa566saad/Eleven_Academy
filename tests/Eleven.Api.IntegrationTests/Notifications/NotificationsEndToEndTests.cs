using System.Diagnostics;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Evaluations.DTOs;
using Eleven.Application.Notifications.DTOs;
using Eleven.Application.Notifications.Interfaces;
using Eleven.Domain.Assignments;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Entities;
using Eleven.Domain.Notifications;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Notifications;

[Collection("IntegrationTests")]
public class NotificationsEndToEndTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory = factory;
    private readonly HttpClient _client = factory.CreateClient();
    private readonly IConfiguration _config = factory.Services.GetRequiredService<IConfiguration>();
    private readonly FakeDateTimeProvider _clock = factory.Services.GetRequiredService<FakeDateTimeProvider>();
    private readonly FakeEmailService _fakeEmail = factory.Services.GetRequiredService<FakeEmailService>();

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

    [Fact]
    public async Task Lifecycle_AnnouncementPublishTriggersInstallmentRemindersAndReadFlow()
    {
        var previousNow = _clock.UtcNowOffset;
        try
        {
            var t0 = new DateTimeOffset(2026, 9, 10, 10, 0, 0, TimeSpan.Zero);
            _clock.SetUtcNow(t0);

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

            var (course, cohort, instructorUser, _, plan) =
                await EvaluationTestData.SeedCourseCohortInstructorAsync(db, new DateOnly(2026, 9, 1));
            var (rubric, criteria) =
                await EvaluationTestData.SeedRubricWithCriteriaAsync(db, course.Id, 1, 10m);
            var (student, enrollment) =
                await EvaluationTestData.SeedEnrolledStudentAsync(db, cohort.Id, plan.Id, EnrollmentStatus.Active, "Nour", "Hassan");

            // Seed 2 installments for step (d)
            var dueSoonInst = await EnrollmentTestData.SeedInstallmentAsync(
                db, enrollment.Id, sequence: 1, dueDate: new DateOnly(2026, 9, 15),
                amount: 1000m, paidAmount: 0m, status: InstallmentStatus.Pending);
            var willBeOverdueInst = await EnrollmentTestData.SeedInstallmentAsync(
                db, enrollment.Id, sequence: 2, dueDate: new DateOnly(2026, 9, 12),
                amount: 500m, paidAmount: 0m, status: InstallmentStatus.Pending);

            // a) Admin creates cohort announcement draft -> student does NOT see it
            AuthorizeAs(Guid.NewGuid(), "admin@e.a", Roles.Admin, Permissions.AnnouncementsWrite, Permissions.AnnouncementsRead);
            var createAnnRes = await _client.PostAsJsonAsync(
                "/api/v1/admin/announcements",
                new CreateAnnouncementRequest("Cohort Welcome", "Welcome to the cohort!", AnnouncementAudienceType.Cohort, cohort.Id, null));
            createAnnRes.StatusCode.Should().Be(HttpStatusCode.Created);
            var draftAnn = await createAnnRes.Content.ReadFromJsonAsync<AnnouncementResponse>();
            draftAnn.Should().NotBeNull();

            AuthorizeAs(student.Id, student.Email!, Roles.Student);
            var prePubFeed = await _client.GetFromJsonAsync<PagedResult<StudentAnnouncementItemDto>>(
                $"/api/v1/me/announcements?cohortId={cohort.Id}");
            prePubFeed!.Items.Should().BeEmpty();

            // b) Admin publishes announcement -> student sees it, gets 1 unread notification + email
            _fakeEmail.Clear();
            AuthorizeAs(Guid.NewGuid(), "admin@e.a", Roles.Admin, Permissions.AnnouncementsWrite);
            var pubAnnRes = await _client.PostAsync($"/api/v1/admin/announcements/{draftAnn!.Id}/publish", null);
            pubAnnRes.StatusCode.Should().Be(HttpStatusCode.OK);

            AuthorizeAs(student.Id, student.Email!, Roles.Student);
            var postPubFeed = await _client.GetFromJsonAsync<PagedResult<StudentAnnouncementItemDto>>(
                $"/api/v1/me/announcements?cohortId={cohort.Id}");
            postPubFeed!.Items.Should().ContainSingle(a => a.Id == draftAnn.Id);

            var inboxAfterAnn = await _client.GetFromJsonAsync<StudentNotificationsResponse>("/api/v1/me/notifications");
            inboxAfterAnn!.UnreadCount.Should().Be(1);
            inboxAfterAnn.Items.Should().ContainSingle(n =>
                n.Type == NotificationType.AnnouncementPublished && n.RelatedEntityId == draftAnn.Id);
            _fakeEmail.SentEmails.Should().ContainSingle(e => e.To == student.Email);

            // c) Instructor creates an assignment + publishes an evaluation -> 3 unread ordered newest first
            _fakeEmail.Clear();
            AuthorizeAs(
                instructorUser.Id,
                instructorUser.Email!,
                Roles.Instructor,
                Permissions.AssignmentsManage,
                Permissions.EvaluationsManage);

            _clock.SetUtcNow(t0.AddMinutes(10));
            var createAssignRes = await _client.PostAsJsonAsync(
                $"/api/v1/instructor/cohorts/{cohort.Id}/assignments",
                new
                {
                    title = "E2E Assignment",
                    description = "Complete the exercise",
                    dueDate = t0.AddDays(5),
                    maxScore = 100m,
                    latePolicy = LatePolicy.Accept,
                    penaltyPercentPerDay = 0m,
                    maxPenaltyPercent = 0m,
                    maxAttempts = (int?)null
                });
            createAssignRes.StatusCode.Should().Be(HttpStatusCode.Created);

            _clock.SetUtcNow(t0.AddMinutes(20));
            var createEvalRes = await _client.PostAsJsonAsync(
                "/api/v1/instructor/evaluations",
                new CreateEvaluationRequest(
                    cohort.Id,
                    student.Id,
                    rubric.Id,
                    new DateOnly(2026, 9, 10),
                    "Great progress",
                    IsVisible: true,
                    Scores: [new ScoreInputDto(criteria[0].Id, 9m)]));
            createEvalRes.StatusCode.Should().Be(HttpStatusCode.Created);

            AuthorizeAs(student.Id, student.Email!, Roles.Student);
            var inbox3 = await _client.GetFromJsonAsync<StudentNotificationsResponse>("/api/v1/me/notifications");
            inbox3!.UnreadCount.Should().Be(3);
            inbox3.Items.Select(i => i.Type).Should().ContainInOrder(
                NotificationType.EvaluationPublished,
                NotificationType.AssignmentCreated,
                NotificationType.AnnouncementPublished);

            // d) Advance clock to 2026-09-13 (dueSoonInst due in 2 days, willBeOverdueInst past due)
            _clock.SetUtcNow(new DateTimeOffset(2026, 9, 13, 10, 0, 0, TimeSpan.Zero));
            _fakeEmail.Clear();

            using (var jobScope = _factory.Services.CreateScope())
            {
                var overdueSvc = jobScope.ServiceProvider.GetRequiredService<IOverdueDetectionService>();
                var reminderSvc = jobScope.ServiceProvider.GetRequiredService<IInstallmentNotificationService>();

                await overdueSvc.MarkOverdueAsync(new DateOnly(2026, 9, 13));
                await reminderSvc.RunAsync();
            }

            var inbox5 = await _client.GetFromJsonAsync<StudentNotificationsResponse>("/api/v1/me/notifications?pageSize=20");
            inbox5!.UnreadCount.Should().Be(5);
            inbox5.Items.Should().ContainSingle(n =>
                n.Type == NotificationType.InstallmentDueSoon && n.RelatedEntityId == dueSoonInst.Id);
            inbox5.Items.Should().ContainSingle(n =>
                n.Type == NotificationType.InstallmentOverdue && n.RelatedEntityId == willBeOverdueInst.Id);
            _fakeEmail.SentEmails.Where(e => e.To == student.Email).Should().HaveCount(2);

            // e) Mark newest notification read -> moves after unread & unreadCount decrements by 1; then read-all -> 0
            var firstId = inbox5.Items[0].Id;
            var markOneRes = await _client.PatchAsync($"/api/v1/me/notifications/{firstId}/read", null);
            markOneRes.StatusCode.Should().Be(HttpStatusCode.NoContent);

            var inboxAfterOne = await _client.GetFromJsonAsync<StudentNotificationsResponse>("/api/v1/me/notifications?pageSize=20");
            inboxAfterOne!.UnreadCount.Should().Be(4);
            inboxAfterOne.Items.Last().Id.Should().Be(firstId);
            inboxAfterOne.Items.Last().IsRead.Should().BeTrue();
            inboxAfterOne.Items.Take(4).Should().OnlyContain(n => !n.IsRead);

            var readAllRes = await _client.PostAsync("/api/v1/me/notifications/read-all", null);
            readAllRes.StatusCode.Should().Be(HttpStatusCode.NoContent);

            var inboxAfterAll = await _client.GetFromJsonAsync<StudentNotificationsResponse>("/api/v1/me/notifications?pageSize=20");
            inboxAfterAll!.UnreadCount.Should().Be(0);
            inboxAfterAll.Items.Should().OnlyContain(n => n.IsRead);
        }
        finally
        {
            _clock.SetUtcNow(previousNow);
        }
    }

    [Fact]
    public async Task ConstantQueryCounts_MeNotificationsAndMeAnnouncements()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"qcnt_{Guid.NewGuid():N}", isPublished: true);
        var cohortSmall = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"QS_{Guid.NewGuid():N}");
        var cohortBig = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"QB_{Guid.NewGuid():N}");
        var plan = new PricingPlan
        {
            Id = Guid.NewGuid(),
            CourseId = course.Id,
            Type = Domain.Pricing.PricingPlanType.Full,
            Price = 1000m,
            InstallmentsCount = 1,
            IsActive = true
        };
        db.PricingPlans.Add(plan);
        await db.SaveChangesAsync();

        var stSmall = await EnrollmentTestData.SeedStudentUserAsync(db, $"qsm_{Guid.NewGuid():N}@e.a");
        var stBig = await EnrollmentTestData.SeedStudentUserAsync(db, $"qbg_{Guid.NewGuid():N}@e.a");
        await EnrollmentTestData.SeedEnrollmentAsync(db, stSmall.Id, cohortSmall.Id, plan.Id, EnrollmentStatus.Active);
        await EnrollmentTestData.SeedEnrollmentAsync(db, stBig.Id, cohortBig.Id, plan.Id, EnrollmentStatus.Active);

        await NotificationTestData.SeedNotificationAsync(db, stSmall.Id, "Small N1", "M1");
        await NotificationTestData.SeedAnnouncementAsync(
            db, "Small A1", "B1", AnnouncementAudienceType.Cohort, cohortSmall.Id, isPublished: true);

        for (var i = 0; i < 6; i++)
        {
            await NotificationTestData.SeedNotificationAsync(db, stBig.Id, $"Big N{i}", $"M{i}");
            await NotificationTestData.SeedAnnouncementAsync(
                db, $"Big A{i}", $"B{i}", AnnouncementAudienceType.Cohort, cohortBig.Id, isPublished: true);
        }

        var counter = new EfSqlCommandCounter();
        using var sub = DiagnosticListener.AllListeners.Subscribe(counter);

        async Task<int> MeasureAsync(string url, Guid userId, string email)
        {
            AuthorizeAs(userId, email, Roles.Student);
            (await _client.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.OK);
            counter.Reset();
            (await _client.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.OK);
            return counter.Count;
        }

        var notifSmall = await MeasureAsync("/api/v1/me/notifications", stSmall.Id, stSmall.Email!);
        var notifBig = await MeasureAsync("/api/v1/me/notifications", stBig.Id, stBig.Email!);
        notifBig.Should().Be(notifSmall);

        var annSmall = await MeasureAsync($"/api/v1/me/announcements?cohortId={cohortSmall.Id}", stSmall.Id, stSmall.Email!);
        var annBig = await MeasureAsync($"/api/v1/me/announcements?cohortId={cohortBig.Id}", stBig.Id, stBig.Email!);
        annBig.Should().Be(annSmall);
    }

    [Fact]
    public async Task CleanDb_MigrationsApplyAndDoubleSeedingIsIdempotent()
    {
        using var baseScope = _factory.Services.CreateScope();
        var baseDb = baseScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var builder = new SqlConnectionStringBuilder(baseDb.Database.GetConnectionString()!)
        {
            InitialCatalog = $"ElevenAcademy_M9Close_{Guid.NewGuid():N}"
        };

        using var ephemeralFactory = _factory.WithWebHostBuilder(webBuilder =>
            webBuilder.UseSetting("ConnectionStrings:Default", builder.ConnectionString));

        using var _ = ephemeralFactory.CreateClient();
        using var scope = ephemeralFactory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<ElevenDbContext>();

        try
        {
            await DbSeeder.SeedAsync(sp);
            var permCount1 = await db.Permissions.CountAsync();
            var rolePermCount1 = await db.RolePermissions.CountAsync();

            var annCodes = new[]
            {
                Permissions.AnnouncementsRead,
                Permissions.AnnouncementsWrite,
                Permissions.AnnouncementsDelete
            };
            (await db.Permissions.CountAsync(p => annCodes.Contains(p.Code))).Should().Be(3);

            // Second seed must be completely idempotent
            await DbSeeder.SeedAsync(sp);
            (await db.Permissions.CountAsync()).Should().Be(permCount1);
            (await db.RolePermissions.CountAsync()).Should().Be(rolePermCount1);

            // Verify Announcements and Notifications tables exist and are queryable
            (await db.Announcements.CountAsync()).Should().Be(0);
            (await db.Notifications.CountAsync()).Should().Be(0);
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

        public void OnCompleted() { }
        public void OnError(Exception error) { }
    }
}

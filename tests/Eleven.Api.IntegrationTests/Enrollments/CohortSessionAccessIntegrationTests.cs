using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Me.Cohorts.DTOs;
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
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Enrollments;

[Collection("IntegrationTests")]
public class CohortSessionAccessIntegrationTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client = factory.CreateClient();
    private readonly IConfiguration _configuration = factory.Services.GetRequiredService<IConfiguration>();

    private string GenerateStudentJwt(Guid userId, string email = "student@eleven.academy")
    {
        var jwtSection = _configuration.GetSection("Jwt");
        var secretKey = jwtSection["Key"] ?? throw new InvalidOperationException("Jwt:Key is not configured.");
        var issuer = jwtSection["Issuer"] ?? "ElevenAcademy";
        var audience = jwtSection["Audience"] ?? "ElevenAcademyClient";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Email, email),
            new(ClaimTypes.Role, Roles.Student)
        };

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static async Task<ApplicationUser> CreateStudentUserAsync(ElevenDbContext db, string email)
    {
        var user = await EnrollmentTestData.SeedStudentUserAsync(db, email);
        var role = await db.Roles.FirstOrDefaultAsync(r => r.Name == Roles.Student);
        if (role is null)
        {
            role = new ApplicationRole
            {
                Id = Guid.NewGuid(),
                Name = Roles.Student,
                NormalizedName = Roles.Student.ToUpperInvariant(),
                Description = "Student role",
                IsSystem = true
            };
            db.Roles.Add(role);
            await db.SaveChangesAsync();
        }

        var hasRole = await db.UserRoles.AnyAsync(ur => ur.UserId == user.Id && ur.RoleId == role.Id);
        if (!hasRole)
        {
            db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = user.Id, RoleId = role.Id });
            await db.SaveChangesAsync();
        }

        return user;
    }

    private async Task<(Cohort Cohort, PricingPlan Plan)> SeedCohortAndPlanAsync()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"crs_access_{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(
            db,
            course.Id,
            code: $"COH_{Guid.NewGuid():N}"[..12],
            status: CohortStatus.Open,
            capacity: 25);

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

    private async Task<Session> SeedSessionAsync(
        Guid cohortId,
        string title = "Session 1",
        int displayOrder = 1,
        string? meetingLink = "https://meet.google.com/test-meet",
        string? room = "Room 101")
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var session = new Session
        {
            Id = Guid.NewGuid(),
            CohortId = cohortId,
            Title = title,
            Description = "Session description",
            Type = SessionType.Live,
            StartsAt = DateTimeOffset.UtcNow.AddDays(1),
            EndsAt = DateTimeOffset.UtcNow.AddDays(1).AddHours(2),
            MeetingLink = meetingLink,
            Room = room,
            DisplayOrder = displayOrder
        };

        db.Sessions.Add(session);
        await db.SaveChangesAsync();
        return session;
    }

    private async Task<(Enrollment Enrollment, Installment Installment)> SeedEnrollmentAsync(
        ApplicationUser student,
        Cohort cohort,
        PricingPlan plan,
        EnrollmentStatus status,
        DateOnly dueDate,
        decimal amount = 1000m,
        decimal paidAmount = 0m,
        InstallmentStatus installmentStatus = InstallmentStatus.Pending)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var priceData = new SnapshotPriceData(
            planType: plan.Type,
            subtotal: amount,
            appliedDiscounts: Array.Empty<AppliedDiscount>(),
            total: amount,
            installments: new[] { amount },
            currency: "EGP",
            calculatedAt: DateTimeOffset.UtcNow);

        var enrollment = await EnrollmentTestData.SeedEnrollmentAsync(
            db,
            student.Id,
            cohort.Id,
            plan.Id,
            status: status,
            priceData: priceData);

        var installment = await EnrollmentTestData.SeedInstallmentAsync(
            db,
            enrollment.Id,
            sequence: 1,
            dueDate: dueDate,
            amount: amount,
            paidAmount: paidAmount,
            status: installmentStatus);

        return (enrollment, installment);
    }

    private async Task SetEnforcePaymentBlockAsync(bool enabled)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var setting = await db.SiteSettings.FirstOrDefaultAsync(s => s.Key == "EnforcePaymentBlock");
        if (setting is null)
        {
            db.SiteSettings.Add(new SiteSetting
            {
                Id = Guid.NewGuid(),
                Key = "EnforcePaymentBlock",
                Value = enabled ? "true" : "false",
                ValueType = "System.Boolean",
                IsPublic = false,
                Description = "Enforce payment block for overdue enrollments",
                CreatedAt = DateTimeOffset.UtcNow
            });
        }
        else
        {
            setting.Value = enabled ? "true" : "false";
        }
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task GetCohortSessions_ActiveAndFullyPaid_Returns200WithSessionsAndMeetingLink()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var student = await CreateStudentUserAsync(db, $"active_paid_{Guid.NewGuid():N}@eleven.academy");

        var (cohort, plan) = await SeedCohortAndPlanAsync();
        var session = await SeedSessionAsync(
            cohort.Id,
            title: "Live Lecture 1",
            displayOrder: 1,
            meetingLink: "https://meet.google.com/active-paid-link",
            room: "Virtual Room A");

        await SeedEnrollmentAsync(
            student,
            cohort,
            plan,
            status: EnrollmentStatus.Active,
            dueDate: DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10)),
            amount: 1000m,
            paidAmount: 1000m,
            installmentStatus: InstallmentStatus.Paid);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateStudentJwt(student.Id, student.Email!));

        var response = await _client.GetAsync($"/api/v1/me/cohorts/{cohort.Id}/sessions");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var sessions = await response.Content.ReadFromJsonAsync<IReadOnlyList<StudentCohortSessionDto>>();
        sessions.Should().NotBeNull();
        sessions!.Should().HaveCount(1);

        var first = sessions[0];
        first.Id.Should().Be(session.Id);
        first.CohortId.Should().Be(cohort.Id);
        first.Title.Should().Be("Live Lecture 1");
        first.MeetingLink.Should().Be("https://meet.google.com/active-paid-link");
        first.Room.Should().Be("Virtual Room A");
        first.DisplayOrder.Should().Be(1);

        // Prove NO recordings are present in the response
        var json = await response.Content.ReadAsStringAsync();
        json.ToLowerInvariant().Should().NotContain("recordings");
    }

    [Fact]
    public async Task GetCohortSessions_OverdueByExactlyGraceDays_Returns200()
    {
        var fakeClock = factory.Services.GetRequiredService<FakeDateTimeProvider>();
        fakeClock.SetUtcNow(new DateTime(2026, 11, 15, 12, 0, 0, DateTimeKind.Utc));
        // Today in Cairo = 2026-11-15
        // GraceDays default = 3
        // DueDate = 2026-11-12 (15 - 12 = 3 days overdue == GraceDays)

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var student = await CreateStudentUserAsync(db, $"grace_exact_{Guid.NewGuid():N}@eleven.academy");

        var (cohort, plan) = await SeedCohortAndPlanAsync();
        await SeedSessionAsync(cohort.Id, title: "Grace Session");

        await SeedEnrollmentAsync(
            student,
            cohort,
            plan,
            status: EnrollmentStatus.Active,
            dueDate: new DateOnly(2026, 11, 12),
            amount: 1000m,
            paidAmount: 0m,
            installmentStatus: InstallmentStatus.Pending);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateStudentJwt(student.Id, student.Email!));

        var response = await _client.GetAsync($"/api/v1/me/cohorts/{cohort.Id}/sessions");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var sessions = await response.Content.ReadFromJsonAsync<IReadOnlyList<StudentCohortSessionDto>>();
        sessions.Should().NotBeNull();
        sessions!.Should().HaveCount(1);
    }

    [Fact]
    public async Task GetCohortSessions_OverdueByGraceDaysPlusOne_Returns403WithPaymentOverdue()
    {
        await SetEnforcePaymentBlockAsync(true);
        try
        {
            var fakeClock = factory.Services.GetRequiredService<FakeDateTimeProvider>();
            fakeClock.SetUtcNow(new DateTime(2026, 11, 15, 12, 0, 0, DateTimeKind.Utc));
            // Today in Cairo = 2026-11-15
            // GraceDays default = 3
            // DueDate = 2026-11-11 (15 - 11 = 4 days overdue > 3)

            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var student = await CreateStudentUserAsync(db, $"overdue_denied_{Guid.NewGuid():N}@eleven.academy");

            var (cohort, plan) = await SeedCohortAndPlanAsync();
            await SeedSessionAsync(cohort.Id, title: "Overdue Session");

            await SeedEnrollmentAsync(
                student,
                cohort,
                plan,
                status: EnrollmentStatus.Active,
                dueDate: new DateOnly(2026, 11, 11),
                amount: 1000m,
                paidAmount: 0m,
                installmentStatus: InstallmentStatus.Pending);

            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateStudentJwt(student.Id, student.Email!));

            var response = await _client.GetAsync($"/api/v1/me/cohorts/{cohort.Id}/sessions");

            response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
            problem.Should().NotBeNull();
            problem!.Title.Should().Be("Access.PaymentOverdue");
        }
        finally
        {
            await SetEnforcePaymentBlockAsync(false);
        }
    }

    [Fact]
    public async Task GetCohortSessions_PayingOverdueInstallment_Restores200()
    {
        await SetEnforcePaymentBlockAsync(true);
        try
        {
            var fakeClock = factory.Services.GetRequiredService<FakeDateTimeProvider>();
            fakeClock.SetUtcNow(new DateTime(2026, 11, 15, 12, 0, 0, DateTimeKind.Utc));

            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var student = await CreateStudentUserAsync(db, $"pay_restore_{Guid.NewGuid():N}@eleven.academy");

            var (cohort, plan) = await SeedCohortAndPlanAsync();
            await SeedSessionAsync(cohort.Id, title: "Restored Session");

            var (_, installment) = await SeedEnrollmentAsync(
                student,
                cohort,
                plan,
                status: EnrollmentStatus.Active,
                dueDate: new DateOnly(2026, 11, 11),
                amount: 1000m,
                paidAmount: 0m,
                installmentStatus: InstallmentStatus.Pending);

            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateStudentJwt(student.Id, student.Email!));

            // 1. Initial call is blocked with 403
            var blockedResponse = await _client.GetAsync($"/api/v1/me/cohorts/{cohort.Id}/sessions");
            blockedResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);

            // 2. Pay the overdue installment
            using (var payScope = factory.Services.CreateScope())
            {
                var payDb = payScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
                var trackedInst = await payDb.Installments.FirstAsync(i => i.Id == installment.Id);
                trackedInst.PaidAmount = trackedInst.Amount;
                trackedInst.Status = InstallmentStatus.Paid;
                await payDb.SaveChangesAsync();
            }

            // 3. Second call is now allowed with 200 OK
            var restoredResponse = await _client.GetAsync($"/api/v1/me/cohorts/{cohort.Id}/sessions");
            restoredResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var sessions = await restoredResponse.Content.ReadFromJsonAsync<IReadOnlyList<StudentCohortSessionDto>>();
            sessions.Should().NotBeNull();
            sessions!.Should().HaveCount(1);
        }
        finally
        {
            await SetEnforcePaymentBlockAsync(false);
        }
    }

    [Theory]
    [InlineData(EnrollmentStatus.Suspended)]
    [InlineData(EnrollmentStatus.Cancelled)]
    public async Task GetCohortSessions_SuspendedOrCancelled_Returns403WithNotActive(EnrollmentStatus nonActiveStatus)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var student = await CreateStudentUserAsync(db, $"nonactive_{nonActiveStatus}_{Guid.NewGuid():N}@eleven.academy");

        var (cohort, plan) = await SeedCohortAndPlanAsync();
        await SeedSessionAsync(cohort.Id, title: "Blocked Session");

        await SeedEnrollmentAsync(
            student,
            cohort,
            plan,
            status: nonActiveStatus,
            dueDate: DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10)),
            amount: 1000m,
            paidAmount: 1000m,
            installmentStatus: InstallmentStatus.Paid);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateStudentJwt(student.Id, student.Email!));

        var response = await _client.GetAsync($"/api/v1/me/cohorts/{cohort.Id}/sessions");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        problem.Should().NotBeNull();
        problem!.Title.Should().Be("Access.NotActive");
    }

    [Fact]
    public async Task GetCohortSessions_NotEnrolled_Returns403WithNotEnrolled()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var student = await CreateStudentUserAsync(db, $"not_enrolled_{Guid.NewGuid():N}@eleven.academy");

        var (cohort, _) = await SeedCohortAndPlanAsync();
        await SeedSessionAsync(cohort.Id, title: "Unenrolled Session");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateStudentJwt(student.Id, student.Email!));

        var response = await _client.GetAsync($"/api/v1/me/cohorts/{cohort.Id}/sessions");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        problem.Should().NotBeNull();
        problem!.Title.Should().Be("Access.NotEnrolled");
    }

    [Fact]
    public async Task GetCohortSessions_AnotherStudentsCohort_Returns403WithNotEnrolled()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var studentA = await CreateStudentUserAsync(db, $"student_a_{Guid.NewGuid():N}@eleven.academy");
        var studentB = await CreateStudentUserAsync(db, $"student_b_{Guid.NewGuid():N}@eleven.academy");

        var (cohort, plan) = await SeedCohortAndPlanAsync();
        await SeedSessionAsync(cohort.Id, title: "Cohort Session");

        // Enroll Student B in the cohort
        await SeedEnrollmentAsync(
            studentB,
            cohort,
            plan,
            status: EnrollmentStatus.Active,
            dueDate: DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10)),
            amount: 1000m,
            paidAmount: 1000m,
            installmentStatus: InstallmentStatus.Paid);

        // Student A attempts to access Student B's cohort sessions
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateStudentJwt(studentA.Id, studentA.Email!));

        var response = await _client.GetAsync($"/api/v1/me/cohorts/{cohort.Id}/sessions");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        problem.Should().NotBeNull();
        problem!.Title.Should().Be("Access.NotEnrolled");
    }

    [Fact]
    public async Task GetCohortSessions_ChangingGraceDays_TakesEffect()
    {
        await SetEnforcePaymentBlockAsync(true);
        try
        {
            var fakeClock = factory.Services.GetRequiredService<FakeDateTimeProvider>();
            fakeClock.SetUtcNow(new DateTime(2026, 11, 15, 12, 0, 0, DateTimeKind.Utc));
            // Today in Cairo = 2026-11-15
            // DueDate = 2026-11-11 (4 days overdue)

            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var student = await CreateStudentUserAsync(db, $"grace_change_{Guid.NewGuid():N}@eleven.academy");

            var (cohort, plan) = await SeedCohortAndPlanAsync();
            await SeedSessionAsync(cohort.Id, title: "Dynamic Grace Session");

            await SeedEnrollmentAsync(
                student,
                cohort,
                plan,
                status: EnrollmentStatus.Active,
                dueDate: new DateOnly(2026, 11, 11),
                amount: 1000m,
                paidAmount: 0m,
                installmentStatus: InstallmentStatus.Pending);

            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateStudentJwt(student.Id, student.Email!));

            // 1. Initially with GraceDays = 3, 4 days overdue is denied (403 Access.PaymentOverdue)
            var initialResponse = await _client.GetAsync($"/api/v1/me/cohorts/{cohort.Id}/sessions");
            initialResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            var initialProblem = await initialResponse.Content.ReadFromJsonAsync<ProblemDetails>();
            initialProblem!.Title.Should().Be("Access.PaymentOverdue");

            try
            {
                // 2. Update GraceDays SiteSetting in DB to 5
                using (var updateScope = factory.Services.CreateScope())
                {
                    var updateDb = updateScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
                    var setting = await updateDb.SiteSettings.FirstOrDefaultAsync(s => s.Key == "GraceDays");
                    if (setting is not null)
                    {
                        setting.Value = "5";
                    }
                    else
                    {
                        updateDb.SiteSettings.Add(new SiteSetting
                        {
                            Id = Guid.NewGuid(),
                            Key = "GraceDays",
                            Value = "5",
                            ValueType = "System.Int32",
                            IsPublic = false
                        });
                    }
                    await updateDb.SaveChangesAsync();
                }

                // 3. Second call now succeeds with 200 OK because 4 <= 5
                var secondResponse = await _client.GetAsync($"/api/v1/me/cohorts/{cohort.Id}/sessions");
                secondResponse.StatusCode.Should().Be(HttpStatusCode.OK);
                var sessions = await secondResponse.Content.ReadFromJsonAsync<IReadOnlyList<StudentCohortSessionDto>>();
                sessions.Should().NotBeNull();
                sessions!.Should().HaveCount(1);
            }
            finally
            {
                // Reset GraceDays back to 3
                using var resetScope = factory.Services.CreateScope();
                var resetDb = resetScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
                var setting = await resetDb.SiteSettings.FirstOrDefaultAsync(s => s.Key == "GraceDays");
                if (setting is not null)
                {
                    setting.Value = "3";
                    await resetDb.SaveChangesAsync();
                }
            }
        }
        finally
        {
            await SetEnforcePaymentBlockAsync(false);
        }
    }

    [Fact]
    public async Task GetCohortSessions_OverdueBeyondGrace_WhenSwitchOff_Returns200Allowed()
    {
        await SetEnforcePaymentBlockAsync(false);

        var fakeClock = factory.Services.GetRequiredService<FakeDateTimeProvider>();
        fakeClock.SetUtcNow(new DateTime(2026, 11, 15, 12, 0, 0, DateTimeKind.Utc));
        // Today = 2026-11-15, Due = 2026-11-10 (5 days overdue > 3 grace days)

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var student = await CreateStudentUserAsync(db, $"overdue_switch_off_{Guid.NewGuid():N}@eleven.academy");

        var (cohort, plan) = await SeedCohortAndPlanAsync();
        await SeedSessionAsync(cohort.Id, title: "Allowed Session Switch Off");

        await SeedEnrollmentAsync(
            student,
            cohort,
            plan,
            status: EnrollmentStatus.Active,
            dueDate: new DateOnly(2026, 11, 10),
            amount: 1000m,
            paidAmount: 0m,
            installmentStatus: InstallmentStatus.Pending);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateStudentJwt(student.Id, student.Email!));

        var response = await _client.GetAsync($"/api/v1/me/cohorts/{cohort.Id}/sessions");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var sessions = await response.Content.ReadFromJsonAsync<IReadOnlyList<StudentCohortSessionDto>>();
        sessions.Should().NotBeNull();
        sessions!.Should().HaveCount(1);
    }

    [Fact]
    public async Task GetCohortSessions_SuspendedStudent_WhenSwitchOff_StillReturns403NotActive()
    {
        await SetEnforcePaymentBlockAsync(false);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var student = await CreateStudentUserAsync(db, $"suspended_switch_off_{Guid.NewGuid():N}@eleven.academy");

        var (cohort, plan) = await SeedCohortAndPlanAsync();
        await SeedSessionAsync(cohort.Id, title: "Blocked Session");

        await SeedEnrollmentAsync(
            student,
            cohort,
            plan,
            status: EnrollmentStatus.Suspended,
            dueDate: DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10)),
            amount: 1000m,
            paidAmount: 1000m,
            installmentStatus: InstallmentStatus.Paid);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateStudentJwt(student.Id, student.Email!));

        var response = await _client.GetAsync($"/api/v1/me/cohorts/{cohort.Id}/sessions");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        problem.Should().NotBeNull();
        problem!.Title.Should().Be("Access.NotActive");
    }

    [Fact]
    public async Task GetCohortSessions_SwitchDynamicUpdate_TakesEffectImmediately()
    {
        var fakeClock = factory.Services.GetRequiredService<FakeDateTimeProvider>();
        fakeClock.SetUtcNow(new DateTime(2026, 11, 15, 12, 0, 0, DateTimeKind.Utc));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var student = await CreateStudentUserAsync(db, $"dynamic_switch_{Guid.NewGuid():N}@eleven.academy");

        var (cohort, plan) = await SeedCohortAndPlanAsync();
        await SeedSessionAsync(cohort.Id, title: "Dynamic Switch Session");

        await SeedEnrollmentAsync(
            student,
            cohort,
            plan,
            status: EnrollmentStatus.Active,
            dueDate: new DateOnly(2026, 11, 10),
            amount: 1000m,
            paidAmount: 0m,
            installmentStatus: InstallmentStatus.Pending);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateStudentJwt(student.Id, student.Email!));

        // 1. Switch is OFF -> 200 OK
        await SetEnforcePaymentBlockAsync(false);
        var offResponse = await _client.GetAsync($"/api/v1/me/cohorts/{cohort.Id}/sessions");
        offResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        try
        {
            // 2. Switch is dynamically turned ON -> 403 Forbidden Access.PaymentOverdue
            await SetEnforcePaymentBlockAsync(true);
            var onResponse = await _client.GetAsync($"/api/v1/me/cohorts/{cohort.Id}/sessions");
            onResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            var problem = await onResponse.Content.ReadFromJsonAsync<ProblemDetails>();
            problem.Should().NotBeNull();
            problem!.Title.Should().Be("Access.PaymentOverdue");
        }
        finally
        {
            await SetEnforcePaymentBlockAsync(false);
        }
    }

    [Fact]
    public async Task GetCohortSessions_Anonymous_Returns401Unauthorized()
    {
        _client.DefaultRequestHeaders.Authorization = null;

        var response = await _client.GetAsync($"/api/v1/me/cohorts/{Guid.NewGuid()}/sessions");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetCohortSessions_ReturnsOrderedByDisplayOrder()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var student = await CreateStudentUserAsync(db, $"ordered_sessions_{Guid.NewGuid():N}@eleven.academy");

        var (cohort, plan) = await SeedCohortAndPlanAsync();

        // Seed 3 sessions out of order: 3, 1, 2
        var s3 = await SeedSessionAsync(cohort.Id, title: "Third Session", displayOrder: 3);
        var s1 = await SeedSessionAsync(cohort.Id, title: "First Session", displayOrder: 1);
        var s2 = await SeedSessionAsync(cohort.Id, title: "Second Session", displayOrder: 2);

        await SeedEnrollmentAsync(
            student,
            cohort,
            plan,
            status: EnrollmentStatus.Active,
            dueDate: DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10)),
            amount: 1000m,
            paidAmount: 1000m,
            installmentStatus: InstallmentStatus.Paid);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateStudentJwt(student.Id, student.Email!));

        var response = await _client.GetAsync($"/api/v1/me/cohorts/{cohort.Id}/sessions");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var sessions = await response.Content.ReadFromJsonAsync<IReadOnlyList<StudentCohortSessionDto>>();
        sessions.Should().NotBeNull();
        sessions!.Should().HaveCount(3);
        sessions![0].Id.Should().Be(s1.Id);
        sessions[0].DisplayOrder.Should().Be(1);
        sessions[1].Id.Should().Be(s2.Id);
        sessions[1].DisplayOrder.Should().Be(2);
        sessions[2].Id.Should().Be(s3.Id);
        sessions[2].DisplayOrder.Should().Be(3);
    }
}

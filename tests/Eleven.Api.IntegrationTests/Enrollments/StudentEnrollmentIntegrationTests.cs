using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Me.Enrollments.DTOs;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Identity;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Enrollments;

[Collection("IntegrationTests")]
public class StudentEnrollmentIntegrationTests(CustomWebApplicationFactory factory)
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

    private async Task<(Enrollment Enrollment, List<Installment> Installments)> SeedStudentEnrollmentAsync(
        ApplicationUser student,
        DateOnly firstDueDate,
        params decimal[] amounts)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"crs_me_{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(
            db,
            course.Id,
            code: $"COH_{Guid.NewGuid():N}"[..12],
            status: CohortStatus.Open,
            capacity: 20);

        var total = amounts.Sum();
        var plan = new PricingPlan
        {
            Id = Guid.NewGuid(),
            CourseId = course.Id,
            Name = $"Plan_{Guid.NewGuid():N}"[..16],
            Type = amounts.Length == 1 ? PricingPlanType.Full : PricingPlanType.Monthly,
            Price = total,
            InstallmentsCount = amounts.Length,
            IsActive = true
        };
        db.PricingPlans.Add(plan);
        await db.SaveChangesAsync();

        var priceData = new SnapshotPriceData(
            planType: plan.Type,
            subtotal: total,
            appliedDiscounts: Array.Empty<AppliedDiscount>(),
            total: total,
            installments: amounts,
            currency: "EGP",
            calculatedAt: DateTimeOffset.UtcNow);

        var enrollment = await EnrollmentTestData.SeedEnrollmentAsync(
            db,
            student.Id,
            cohort.Id,
            plan.Id,
            status: EnrollmentStatus.Active,
            priceData: priceData);

        var installments = new List<Installment>();
        for (int i = 0; i < amounts.Length; i++)
        {
            var inst = await EnrollmentTestData.SeedInstallmentAsync(
                db,
                enrollment.Id,
                sequence: i + 1,
                dueDate: firstDueDate.AddMonths(i),
                amount: amounts[i],
                paidAmount: 0m,
                status: InstallmentStatus.Pending);
            installments.Add(inst);
        }

        return (enrollment, installments);
    }

    [Fact]
    public async Task StudentA_CannotReadStudentB_EnrollmentOrInstallments_Returns404()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var studentA = await CreateStudentUserAsync(db, $"stda_{Guid.NewGuid():N}@eleven.academy");
        var studentB = await CreateStudentUserAsync(db, $"stdb_{Guid.NewGuid():N}@eleven.academy");

        var (enrollmentB, _) = await SeedStudentEnrollmentAsync(studentB, new DateOnly(2026, 12, 1), 1000m);

        // Student A requests Student B's enrollment installments
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateStudentJwt(studentA.Id));

        var res = await _client.GetAsync($"/api/v1/me/enrollments/{enrollmentB.Id}/installments");
        res.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Student A lists their enrollments -> does NOT contain student B's enrollment
        var listRes = await _client.GetAsync("/api/v1/me/enrollments");
        listRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var enrollments = await listRes.Content.ReadFromJsonAsync<List<StudentEnrollmentDto>>();
        enrollments.Should().NotBeNull();
        enrollments.Should().NotContain(e => e.Id == enrollmentB.Id);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(-1, 10)]
    [InlineData(1, 0)]
    [InlineData(1, -5)]
    [InlineData(1, 101)]
    public async Task GetMyPayments_PaginationBounds_Returns400BadRequest(int page, int pageSize)
    {
        var studentId = Guid.NewGuid();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateStudentJwt(studentId));

        var res = await _client.GetAsync($"/api/v1/me/payments?page={page}&pageSize={pageSize}");
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public void StudentDtos_Serialization_ContainsNoAdminOnlyFields()
    {
        var enrollmentDto = new StudentEnrollmentDto(
            Id: Guid.NewGuid(),
            CohortId: Guid.NewGuid(),
            CohortCode: "COH-01",
            CourseId: Guid.NewGuid(),
            PlanId: Guid.NewGuid(),
            PlanName: "Full Plan",
            Status: EnrollmentStatus.Active,
            TotalAmount: 1000m,
            PaidAmount: 500m,
            Outstanding: 500m,
            EnrolledAt: DateTimeOffset.UtcNow);

        var balance = new EnrollmentBalance(1000m, 500m, 500m, 0m, 0);
        var installmentsDto = new StudentEnrollmentInstallmentsDto(
            EnrollmentId: Guid.NewGuid(),
            Balance: balance,
            Installments: new[]
            {
                new StudentInstallmentDto(
                    Guid.NewGuid(),
                    1,
                    new DateOnly(2026, 12, 1),
                    1000m,
                    500m,
                    500m,
                    InstallmentStatus.Pending,
                    InstallmentStatus.Pending)
            });

        var paymentDto = new StudentPaymentDto(
            Id: Guid.NewGuid(),
            EnrollmentId: Guid.NewGuid(),
            Amount: 500m,
            Method: PaymentMethod.Cash,
            Status: PaymentStatus.Completed,
            ReceivedAt: DateTimeOffset.UtcNow,
            RefundedAt: null,
            Allocations: new[]
            {
                new StudentPaymentAllocationDto(Guid.NewGuid(), 500m)
            });

        var enrollmentJson = JsonSerializer.Serialize(enrollmentDto).ToLowerInvariant();
        var installmentsJson = JsonSerializer.Serialize(installmentsDto).ToLowerInvariant();
        var paymentJson = JsonSerializer.Serialize(paymentDto).ToLowerInvariant();

        var combinedJson = $"{enrollmentJson} {installmentsJson} {paymentJson}";

        // Admin-only fields that must NEVER appear in student-facing JSON
        combinedJson.Should().NotContain("receivedby");
        combinedJson.Should().NotContain("notes");
        combinedJson.Should().NotContain("refundedby");
        combinedJson.Should().NotContain("refundreason");
        combinedJson.Should().NotContain("clientrequestid");
        combinedJson.Should().NotContain("gateway");
    }

    [Fact]
    public async Task AnonymousRequests_Return401Unauthorized()
    {
        _client.DefaultRequestHeaders.Authorization = null;

        var res1 = await _client.GetAsync("/api/v1/me/enrollments");
        res1.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var res2 = await _client.GetAsync($"/api/v1/me/enrollments/{Guid.NewGuid()}/installments");
        res2.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var res3 = await _client.GetAsync("/api/v1/me/payments");
        res3.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task EffectiveOverdue_AppearsWhenFakeClockPassesDueDate()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var student = await CreateStudentUserAsync(db, $"std_ovd_test_{Guid.NewGuid():N}@eleven.academy");
        var dueDate = new DateOnly(2026, 11, 20);

        var (enrollment, installments) = await SeedStudentEnrollmentAsync(student, dueDate, 1000m);

        var fakeClock = factory.Services.GetRequiredService<FakeDateTimeProvider>();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateStudentJwt(student.Id));

        // 1. Clock before due date (2026-11-19) -> Pending
        fakeClock.SetUtcNow(new DateTimeOffset(2026, 11, 19, 10, 0, 0, TimeSpan.Zero));

        var beforeRes = await _client.GetAsync($"/api/v1/me/enrollments/{enrollment.Id}/installments");
        beforeRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var beforeDto = await beforeRes.Content.ReadFromJsonAsync<StudentEnrollmentInstallmentsDto>();
        beforeDto.Should().NotBeNull();
        beforeDto!.Balance.OverdueCount.Should().Be(0);
        beforeDto.Balance.OverdueAmount.Should().Be(0m);
        beforeDto.Installments[0].EffectiveStatus.Should().Be(InstallmentStatus.Pending);

        // 2. Clock after due date (2026-11-21) -> dynamically effective Overdue
        fakeClock.SetUtcNow(new DateTimeOffset(2026, 11, 21, 10, 0, 0, TimeSpan.Zero));

        var afterRes = await _client.GetAsync($"/api/v1/me/enrollments/{enrollment.Id}/installments");
        afterRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var afterDto = await afterRes.Content.ReadFromJsonAsync<StudentEnrollmentInstallmentsDto>();
        afterDto.Should().NotBeNull();
        afterDto!.Balance.OverdueCount.Should().Be(1);
        afterDto.Balance.OverdueAmount.Should().Be(1000m);
        afterDto.Installments[0].EffectiveStatus.Should().Be(InstallmentStatus.Overdue);
    }

    [Fact]
    public async Task UserWithNoEnrollments_GetsEmptyLists()
    {
        var emptyStudentId = Guid.NewGuid();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateStudentJwt(emptyStudentId));

        // 1. Enrollments list is empty
        var enrollmentsRes = await _client.GetAsync("/api/v1/me/enrollments");
        enrollmentsRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var enrollments = await enrollmentsRes.Content.ReadFromJsonAsync<List<StudentEnrollmentDto>>();
        enrollments.Should().NotBeNull();
        enrollments.Should().BeEmpty();

        // 2. Payments list is empty
        var paymentsRes = await _client.GetAsync("/api/v1/me/payments");
        paymentsRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var payments = await paymentsRes.Content.ReadFromJsonAsync<Eleven.Domain.Common.PagedResult<StudentPaymentDto>>();
        payments.Should().NotBeNull();
        payments!.TotalCount.Should().Be(0);
        payments.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task GetMyPayments_ReturnsNewestFirst_AndShowsRefundedStatus()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var student = await CreateStudentUserAsync(db, $"std_pay_hist_{Guid.NewGuid():N}@eleven.academy");
        var (enrollment, installments) = await SeedStudentEnrollmentAsync(student, new DateOnly(2026, 12, 1), 1000m);

        // Add 2 payments: older completed payment, newer refunded payment
        var payment1 = new Payment
        {
            Id = Guid.NewGuid(),
            EnrollmentId = enrollment.Id,
            Amount = 400m,
            Method = PaymentMethod.Cash,
            Status = PaymentStatus.Completed,
            ReceivedAt = DateTimeOffset.UtcNow.AddDays(-2),
            CreatedAt = DateTimeOffset.UtcNow.AddDays(-2)
        };
        payment1.Allocations.Add(new PaymentAllocation
        {
            Id = Guid.NewGuid(),
            PaymentId = payment1.Id,
            InstallmentId = installments[0].Id,
            Amount = 400m
        });

        var payment2 = new Payment
        {
            Id = Guid.NewGuid(),
            EnrollmentId = enrollment.Id,
            Amount = 600m,
            Method = PaymentMethod.Cash,
            Status = PaymentStatus.Refunded,
            ReceivedAt = DateTimeOffset.UtcNow.AddDays(-1),
            RefundedAt = DateTimeOffset.UtcNow,
            RefundReason = "Admin refund reason",
            CreatedAt = DateTimeOffset.UtcNow.AddDays(-1)
        };
        payment2.Allocations.Add(new PaymentAllocation
        {
            Id = Guid.NewGuid(),
            PaymentId = payment2.Id,
            InstallmentId = installments[0].Id,
            Amount = 600m
        });

        db.Payments.AddRange(payment1, payment2);
        await db.SaveChangesAsync();

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateStudentJwt(student.Id));

        var res = await _client.GetAsync("/api/v1/me/payments");
        res.StatusCode.Should().Be(HttpStatusCode.OK);

        var paged = await res.Content.ReadFromJsonAsync<Eleven.Domain.Common.PagedResult<StudentPaymentDto>>();
        paged.Should().NotBeNull();
        paged!.TotalCount.Should().Be(2);
        paged.Items.Should().HaveCount(2);

        // Newest first: payment2 (received -1 day) before payment1 (received -2 days)
        paged.Items[0].Id.Should().Be(payment2.Id);
        paged.Items[0].Status.Should().Be(PaymentStatus.Refunded);
        paged.Items[0].RefundedAt.Should().NotBeNull();

        paged.Items[1].Id.Should().Be(payment1.Id);
        paged.Items[1].Status.Should().Be(PaymentStatus.Completed);
        paged.Items[1].RefundedAt.Should().BeNull();
    }
}

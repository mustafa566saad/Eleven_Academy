using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Payments.Record;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Identity;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Payments;

public class AdminPaymentsIntegrationTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client = factory.CreateClient();
    private readonly IConfiguration _configuration = factory.Services.GetRequiredService<IConfiguration>();

    private string GenerateAdminJwt(Guid? userId = null)
    {
        var jwtSection = _configuration.GetSection("Jwt");
        var secretKey = jwtSection["Key"] ?? throw new InvalidOperationException("Jwt:Key is not configured.");
        var issuer = jwtSection["Issuer"] ?? "ElevenAcademy";
        var audience = jwtSection["Audience"] ?? "ElevenAcademyClient";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, (userId ?? Guid.NewGuid()).ToString()),
            new(ClaimTypes.Email, "admin@eleven.academy"),
            new(ClaimTypes.Role, Roles.Admin),
            new("permission", Permissions.EnrollmentsRead),
            new("permission", Permissions.PaymentsRead),
            new("permission", Permissions.PaymentsWrite)
        };

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private string GenerateStudentJwt()
    {
        var jwtSection = _configuration.GetSection("Jwt");
        var secretKey = jwtSection["Key"] ?? throw new InvalidOperationException("Jwt:Key is not configured.");
        var issuer = jwtSection["Issuer"] ?? "ElevenAcademy";
        var audience = jwtSection["Audience"] ?? "ElevenAcademyClient";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new(ClaimTypes.Email, "student@eleven.academy"),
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

    private async Task<(Enrollment Enrollment, List<Installment> Installments)> SeedEnrollmentWithInstallmentsAsync(
        EnrollmentStatus status = EnrollmentStatus.Active,
        params decimal[] installmentAmounts)
    {
        if (installmentAmounts.Length == 0)
        {
            installmentAmounts = [1000m];
        }

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var student = await EnrollmentTestData.SeedStudentUserAsync(db, $"std_pay_{Guid.NewGuid():N}@eleven.academy");
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"crs_pay_{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"COH_{Guid.NewGuid():N}"[..12], status: CohortStatus.Open, capacity: 20);
        var total = installmentAmounts.Sum();

        var plan = new PricingPlan
        {
            Id = Guid.NewGuid(),
            CourseId = course.Id,
            Name = $"Plan_{Guid.NewGuid():N}"[..16],
            Type = installmentAmounts.Length == 1 ? PricingPlanType.Full : PricingPlanType.Monthly,
            Price = total,
            InstallmentsCount = installmentAmounts.Length,
            IsActive = true
        };
        db.PricingPlans.Add(plan);
        await db.SaveChangesAsync();

        var snapshot = new SnapshotPriceData(
            planType: plan.Type,
            subtotal: total,
            appliedDiscounts: Array.Empty<AppliedDiscount>(),
            total: total,
            installments: installmentAmounts,
            currency: "EGP",
            calculatedAt: DateTimeOffset.UtcNow);

        var enrollment = await EnrollmentTestData.SeedEnrollmentAsync(
            db,
            student.Id,
            cohort.Id,
            plan.Id,
            status: status,
            priceData: snapshot);

        var installments = new List<Installment>();
        var baseDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30));
        for (int i = 0; i < installmentAmounts.Length; i++)
        {
            var inst = await EnrollmentTestData.SeedInstallmentAsync(
                db,
                enrollment.Id,
                sequence: i + 1,
                dueDate: baseDate.AddMonths(i),
                amount: installmentAmounts[i],
                paidAmount: 0m,
                status: InstallmentStatus.Pending);
            installments.Add(inst);
        }

        return (enrollment, installments);
    }

    [Fact]
    public async Task RecordCashPayment_ExactPayment_MarksInstallmentPaidAndZeroOutstanding()
    {
        var adminId = Guid.NewGuid();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateAdminJwt(adminId));

        var (enrollment, installments) = await SeedEnrollmentWithInstallmentsAsync(EnrollmentStatus.Active, 1000m);
        var receivedAt = new DateTimeOffset(2026, 5, 10, 14, 30, 0, TimeSpan.Zero);

        var request = new RecordPaymentRequest(
            Amount: 1000m,
            ReceivedAt: receivedAt,
            Notes: "Full cash payment");

        var response = await _client.PostAsJsonAsync($"/api/v1/admin/enrollments/{enrollment.Id}/payments", request);

        response.StatusCode.Should().Be(HttpStatusCode.Created);

        var body = await response.Content.ReadFromJsonAsync<RecordCashPaymentResult>();
        body.Should().NotBeNull();
        body!.Payment.EnrollmentId.Should().Be(enrollment.Id);
        body.Payment.Amount.Should().Be(1000m);
        body.Payment.Method.Should().Be(PaymentMethod.Cash);
        body.Payment.Status.Should().Be(PaymentStatus.Completed);
        body.Payment.ReceivedAt.Should().Be(receivedAt);
        body.Payment.ReceivedBy.Should().Be(adminId.ToString());
        body.Payment.Notes.Should().Be("Full cash payment");
        body.Payment.Allocations.Should().ContainSingle(a => a.InstallmentId == installments[0].Id && a.Amount == 1000m);

        body.Balance.TotalAmount.Should().Be(1000m);
        body.Balance.PaidAmount.Should().Be(1000m);
        body.Balance.Outstanding.Should().Be(0m);

        using var verifyScope = factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var savedInst = await verifyDb.Installments.FirstAsync(i => i.Id == installments[0].Id);
        savedInst.PaidAmount.Should().Be(1000m);
        savedInst.Status.Should().Be(InstallmentStatus.Paid);

        var savedPayment = await verifyDb.Payments.FirstAsync(p => p.Id == body.Payment.Id);
        savedPayment.GatewayName.Should().BeNull();
        savedPayment.GatewayTransactionId.Should().BeNull();
        savedPayment.GatewayStatus.Should().BeNull();
    }

    [Fact]
    public async Task RecordCashPayment_PartialPayment_UpdatesPaidAmountAndKeepsPending()
    {
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateAdminJwt());

        var (enrollment, installments) = await SeedEnrollmentWithInstallmentsAsync(EnrollmentStatus.Active, 1000m);

        var response = await _client.PostAsJsonAsync(
            $"/api/v1/admin/enrollments/{enrollment.Id}/payments",
            new RecordPaymentRequest(Amount: 350m));

        response.StatusCode.Should().Be(HttpStatusCode.Created);

        var body = await response.Content.ReadFromJsonAsync<RecordCashPaymentResult>();
        body.Should().NotBeNull();
        body!.Payment.Amount.Should().Be(350m);
        body.Balance.TotalAmount.Should().Be(1000m);
        body.Balance.PaidAmount.Should().Be(350m);
        body.Balance.Outstanding.Should().Be(650m);

        using var verifyScope = factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var savedInst = await verifyDb.Installments.FirstAsync(i => i.Id == installments[0].Id);
        savedInst.PaidAmount.Should().Be(350m);
        savedInst.Status.Should().Be(InstallmentStatus.Pending);
    }

    [Fact]
    public async Task RecordCashPayment_FifoSpillAcrossInstallments_AllocatesInDueDateOrder()
    {
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateAdminJwt());

        var (enrollment, installments) = await SeedEnrollmentWithInstallmentsAsync(EnrollmentStatus.Active, 1000m, 1000m, 1000m);

        var response = await _client.PostAsJsonAsync(
            $"/api/v1/admin/enrollments/{enrollment.Id}/payments",
            new RecordPaymentRequest(Amount: 2400m));

        response.StatusCode.Should().Be(HttpStatusCode.Created);

        var body = await response.Content.ReadFromJsonAsync<RecordCashPaymentResult>();
        body.Should().NotBeNull();
        body!.Payment.Allocations.Should().HaveCount(3);
        body.Payment.Allocations.Should().Contain(a => a.InstallmentId == installments[0].Id && a.Amount == 1000m);
        body.Payment.Allocations.Should().Contain(a => a.InstallmentId == installments[1].Id && a.Amount == 1000m);
        body.Payment.Allocations.Should().Contain(a => a.InstallmentId == installments[2].Id && a.Amount == 400m);

        body.Balance.TotalAmount.Should().Be(3000m);
        body.Balance.PaidAmount.Should().Be(2400m);
        body.Balance.Outstanding.Should().Be(600m);

        using var verifyScope = factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var dbInstallments = await verifyDb.Installments
            .Where(i => i.EnrollmentId == enrollment.Id)
            .OrderBy(i => i.Sequence)
            .ToListAsync();

        dbInstallments[0].PaidAmount.Should().Be(1000m);
        dbInstallments[0].Status.Should().Be(InstallmentStatus.Paid);
        dbInstallments[1].PaidAmount.Should().Be(1000m);
        dbInstallments[1].Status.Should().Be(InstallmentStatus.Paid);
        dbInstallments[2].PaidAmount.Should().Be(400m);
        dbInstallments[2].Status.Should().Be(InstallmentStatus.Pending);
    }

    [Fact]
    public async Task RecordCashPayment_WithTargetInstallment_AppliesOnlyToTarget()
    {
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateAdminJwt());

        var (enrollment, installments) = await SeedEnrollmentWithInstallmentsAsync(EnrollmentStatus.Active, 1000m, 1000m);

        var response = await _client.PostAsJsonAsync(
            $"/api/v1/admin/enrollments/{enrollment.Id}/payments",
            new RecordPaymentRequest(Amount: 500m, TargetInstallmentId: installments[1].Id));

        response.StatusCode.Should().Be(HttpStatusCode.Created);

        var body = await response.Content.ReadFromJsonAsync<RecordCashPaymentResult>();
        body.Should().NotBeNull();
        body!.Payment.Allocations.Should().ContainSingle(a => a.InstallmentId == installments[1].Id && a.Amount == 500m);

        using var verifyScope = factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var dbInst1 = await verifyDb.Installments.FirstAsync(i => i.Id == installments[0].Id);
        var dbInst2 = await verifyDb.Installments.FirstAsync(i => i.Id == installments[1].Id);

        dbInst1.PaidAmount.Should().Be(0m);
        dbInst1.Status.Should().Be(InstallmentStatus.Pending);
        dbInst2.PaidAmount.Should().Be(500m);
        dbInst2.Status.Should().Be(InstallmentStatus.Pending);
    }

    [Fact]
    public async Task RecordCashPayment_OverpayRejected_Returns400AndPersistsNothing()
    {
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateAdminJwt());

        var (enrollment, _) = await SeedEnrollmentWithInstallmentsAsync(EnrollmentStatus.Active, 1000m);

        var response = await _client.PostAsJsonAsync(
            $"/api/v1/admin/enrollments/{enrollment.Id}/payments",
            new RecordPaymentRequest(Amount: 1200m));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        problem.Should().NotBeNull();
        problem!.Title.Should().Be("Payment.ExceedsOutstanding");

        using var verifyScope = factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var paymentsCount = await verifyDb.Payments.CountAsync(p => p.EnrollmentId == enrollment.Id);
        paymentsCount.Should().Be(0);
    }

    [Fact]
    public async Task RecordCashPayment_CancelledEnrollment_RejectedWithPaymentEnrollmentCancelled()
    {
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateAdminJwt());

        var (enrollment, _) = await SeedEnrollmentWithInstallmentsAsync(EnrollmentStatus.Cancelled, 1000m);

        var response = await _client.PostAsJsonAsync(
            $"/api/v1/admin/enrollments/{enrollment.Id}/payments",
            new RecordPaymentRequest(Amount: 500m));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        problem.Should().NotBeNull();
        problem!.Title.Should().Be("Payment.EnrollmentCancelled");

        using var verifyScope = factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var paymentsCount = await verifyDb.Payments.CountAsync(p => p.EnrollmentId == enrollment.Id);
        paymentsCount.Should().Be(0);
    }

    [Fact]
    public async Task RecordCashPayment_SameClientRequestIdTwice_CreatesOnePaymentAndReturns200OnReplay()
    {
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateAdminJwt());

        var (enrollment, installments) = await SeedEnrollmentWithInstallmentsAsync(EnrollmentStatus.Active, 1000m);
        var clientRequestId = $"req_{Guid.NewGuid():N}";
        var request = new RecordPaymentRequest(Amount: 400m, ClientRequestId: clientRequestId);

        var firstResponse = await _client.PostAsJsonAsync($"/api/v1/admin/enrollments/{enrollment.Id}/payments", request);
        firstResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var firstBody = await firstResponse.Content.ReadFromJsonAsync<RecordCashPaymentResult>();
        firstBody.Should().NotBeNull();

        var secondResponse = await _client.PostAsJsonAsync($"/api/v1/admin/enrollments/{enrollment.Id}/payments", request);
        secondResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var secondBody = await secondResponse.Content.ReadFromJsonAsync<RecordCashPaymentResult>();
        secondBody.Should().NotBeNull();

        secondBody!.Payment.Id.Should().Be(firstBody!.Payment.Id);
        secondBody.Payment.Amount.Should().Be(400m);
        secondBody.Balance.PaidAmount.Should().Be(400m);
        secondBody.Balance.Outstanding.Should().Be(600m);

        using var verifyScope = factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var paymentsCount = await verifyDb.Payments.CountAsync(p => p.EnrollmentId == enrollment.Id);
        paymentsCount.Should().Be(1);

        var savedInst = await verifyDb.Installments.FirstAsync(i => i.Id == installments[0].Id);
        savedInst.PaidAmount.Should().Be(400m);
    }

    [Fact]
    public async Task RecordCashPayment_TwoParallelPaymentsOnOneInstallment_NeverExceedAmount()
    {
        var token = GenerateAdminJwt();
        var (enrollment, installments) = await SeedEnrollmentWithInstallmentsAsync(EnrollmentStatus.Active, 1000m);

        using var client1 = factory.CreateClient();
        using var client2 = factory.CreateClient();
        client1.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        client2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var req1 = new RecordPaymentRequest(Amount: 600m, TargetInstallmentId: installments[0].Id);
        var req2 = new RecordPaymentRequest(Amount: 600m, TargetInstallmentId: installments[0].Id);

        var task1 = client1.PostAsJsonAsync($"/api/v1/admin/enrollments/{enrollment.Id}/payments", req1);
        var task2 = client2.PostAsJsonAsync($"/api/v1/admin/enrollments/{enrollment.Id}/payments", req2);

        var responses = await Task.WhenAll(task1, task2);

        var createdCount = responses.Count(r => r.StatusCode == HttpStatusCode.Created);
        var rejectedCount = responses.Count(r =>
            r.StatusCode == HttpStatusCode.Conflict || r.StatusCode == HttpStatusCode.BadRequest);

        createdCount.Should().Be(1, "only one 600 payment can succeed on a 1000 installment");
        rejectedCount.Should().Be(1, "the second parallel payment must be rejected with 409 or 400");

        using var verifyScope = factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var savedInst = await verifyDb.Installments.FirstAsync(i => i.Id == installments[0].Id);
        savedInst.PaidAmount.Should().BeLessThanOrEqualTo(savedInst.Amount);
        savedInst.PaidAmount.Should().Be(600m);

        var paymentsCount = await verifyDb.Payments.CountAsync(p => p.EnrollmentId == enrollment.Id);
        paymentsCount.Should().Be(1);
    }

    [Fact]
    public async Task RecordCashPayment_NonAdminUser_Returns403Forbidden()
    {
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateStudentJwt());

        var response = await _client.PostAsJsonAsync(
            $"/api/v1/admin/enrollments/{Guid.NewGuid()}/payments",
            new RecordPaymentRequest(Amount: 100m));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task RecordCashPayment_UnknownEnrollment_Returns404NotFound()
    {
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateAdminJwt());

        var response = await _client.PostAsJsonAsync(
            $"/api/v1/admin/enrollments/{Guid.NewGuid()}/payments",
            new RecordPaymentRequest(Amount: 100m));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}

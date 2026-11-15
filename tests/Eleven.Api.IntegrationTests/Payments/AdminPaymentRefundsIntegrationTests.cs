using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Payments.Record;
using Eleven.Application.Payments.Refund;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Payments;

public class AdminPaymentRefundsIntegrationTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client = factory.CreateClient();
    private readonly IConfiguration _configuration = factory.Services.GetRequiredService<IConfiguration>();

    private string GenerateAdminRefundJwt(Guid? userId = null)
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
            new("permission", Permissions.PaymentsWrite),
            new("permission", Permissions.PaymentsRefund)
        };

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private string GeneratePaymentsWriteOnlyJwt(Guid? userId = null)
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
            new(ClaimTypes.Email, "staff@eleven.academy"),
            new(ClaimTypes.Role, Roles.Admin),
            new("permission", Permissions.EnrollmentsRead),
            new("permission", Permissions.PaymentsRead),
            new("permission", Permissions.PaymentsWrite)
            // Note: Permissions.PaymentsRefund is intentionally omitted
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

        var student = await EnrollmentTestData.SeedStudentUserAsync(db, $"std_ref_{Guid.NewGuid():N}@eleven.academy");
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"crs_ref_{Guid.NewGuid():N}");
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
    public async Task Refund_RestoresEveryInstallment_ThatFifoPaymentSpilledAcross()
    {
        var token = GenerateAdminRefundJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // 3 installments: 1000, 1000, 1000 = 3000 total
        var (enrollment, _) = await SeedEnrollmentWithInstallmentsAsync(
            EnrollmentStatus.Active,
            1000m, 1000m, 1000m);

        // Record a FIFO payment of 2500m: covers Inst 1 (1000), Inst 2 (1000), Inst 3 (500)
        var payReq = new RecordPaymentRequest(Amount: 2500m);
        var payResponse = await _client.PostAsJsonAsync($"/api/v1/admin/enrollments/{enrollment.Id}/payments", payReq);
        payResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var payResult = await payResponse.Content.ReadFromJsonAsync<RecordCashPaymentResult>();
        payResult.Should().NotBeNull();
        var paymentId = payResult!.Payment.Id;

        // Verify installments were updated by the payment
        using (var verifyScope = factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var insts = await db.Installments.Where(i => i.EnrollmentId == enrollment.Id).OrderBy(i => i.Sequence).ToListAsync();
            insts[0].PaidAmount.Should().Be(1000m);
            insts[0].Status.Should().Be(InstallmentStatus.Paid);
            insts[1].PaidAmount.Should().Be(1000m);
            insts[1].Status.Should().Be(InstallmentStatus.Paid);
            insts[2].PaidAmount.Should().Be(500m);
            insts[2].Status.Should().Be(InstallmentStatus.Pending);
        }

        // Now refund the payment
        var refundReq = new RefundPaymentRequest("Student withdrew and requested full refund");
        var refundResponse = await _client.PostAsJsonAsync($"/api/v1/admin/payments/{paymentId}/refund", refundReq);

        refundResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var refundResult = await refundResponse.Content.ReadFromJsonAsync<RefundPaymentResult>();
        refundResult.Should().NotBeNull();

        // Check response structure
        refundResult!.Payment.Id.Should().Be(paymentId);
        refundResult.Payment.Status.Should().Be(PaymentStatus.Refunded);
        refundResult.Payment.RefundedAt.Should().NotBeNull();
        refundResult.Payment.RefundReason.Should().Be("Student withdrew and requested full refund");
        refundResult.Payment.Allocations.Should().HaveCount(3);

        // Check response balance
        refundResult.Balance.TotalAmount.Should().Be(3000m);
        refundResult.Balance.PaidAmount.Should().Be(0m);
        refundResult.Balance.Outstanding.Should().Be(3000m);

        // Verify database: every installment is fully restored to 0 paid and Pending status
        using (var verifyScope = factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var insts = await db.Installments.Where(i => i.EnrollmentId == enrollment.Id).OrderBy(i => i.Sequence).ToListAsync();
            insts[0].PaidAmount.Should().Be(0m);
            insts[0].Status.Should().Be(InstallmentStatus.Pending);
            insts[1].PaidAmount.Should().Be(0m);
            insts[1].Status.Should().Be(InstallmentStatus.Pending);
            insts[2].PaidAmount.Should().Be(0m);
            insts[2].Status.Should().Be(InstallmentStatus.Pending);

            var dbPayment = await db.Payments.FirstAsync(p => p.Id == paymentId);
            dbPayment.Status.Should().Be(PaymentStatus.Refunded);
            dbPayment.RefundedAt.Should().NotBeNull();
            dbPayment.RefundReason.Should().Be("Student withdrew and requested full refund");
        }
    }

    [Fact]
    public async Task Refund_RefundingTwice_Returns409Conflict()
    {
        var token = GenerateAdminRefundJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var (enrollment, _) = await SeedEnrollmentWithInstallmentsAsync(EnrollmentStatus.Active, 1000m);

        var payReq = new RecordPaymentRequest(Amount: 1000m);
        var payResponse = await _client.PostAsJsonAsync($"/api/v1/admin/enrollments/{enrollment.Id}/payments", payReq);
        payResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var payResult = await payResponse.Content.ReadFromJsonAsync<RecordCashPaymentResult>();
        var paymentId = payResult!.Payment.Id;

        // 1st refund -> 200 OK
        var refundResponse1 = await _client.PostAsJsonAsync(
            $"/api/v1/admin/payments/{paymentId}/refund",
            new RefundPaymentRequest("First refund"));
        refundResponse1.StatusCode.Should().Be(HttpStatusCode.OK);

        // 2nd refund -> 409 Conflict (Payment.AlreadyRefunded)
        var refundResponse2 = await _client.PostAsJsonAsync(
            $"/api/v1/admin/payments/{paymentId}/refund",
            new RefundPaymentRequest("Second refund attempt"));
        refundResponse2.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var problem = await refundResponse2.Content.ReadFromJsonAsync<ProblemDetails>();
        problem.Should().NotBeNull();
        problem!.Title.Should().Be("Payment.AlreadyRefunded");
    }

    [Fact]
    public async Task Refund_WaivedInstallment_StaysWaived()
    {
        var token = GenerateAdminRefundJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var (enrollment, installments) = await SeedEnrollmentWithInstallmentsAsync(EnrollmentStatus.Active, 1000m);

        var payReq = new RecordPaymentRequest(Amount: 1000m);
        var payResponse = await _client.PostAsJsonAsync($"/api/v1/admin/enrollments/{enrollment.Id}/payments", payReq);
        payResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var payResult = await payResponse.Content.ReadFromJsonAsync<RecordCashPaymentResult>();
        var paymentId = payResult!.Payment.Id;

        // Admin subsequently marks the installment as Waived
        using (var setupScope = factory.Services.CreateScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var inst = await db.Installments.FirstAsync(i => i.Id == installments[0].Id);
            inst.Status = InstallmentStatus.Waived;
            await db.SaveChangesAsync();
        }

        // Refund the payment
        var refundResponse = await _client.PostAsJsonAsync(
            $"/api/v1/admin/payments/{paymentId}/refund",
            new RefundPaymentRequest("Administrative refund of waived installment"));
        refundResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // Verify in DB that installment PaidAmount is reduced to 0, but Status remains Waived
        using (var verifyScope = factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var inst = await db.Installments.FirstAsync(i => i.Id == installments[0].Id);
            inst.PaidAmount.Should().Be(0m);
            inst.Status.Should().Be(InstallmentStatus.Waived);
        }
    }

    [Fact]
    public async Task Refund_UnknownPaymentId_Returns404NotFound()
    {
        var token = GenerateAdminRefundJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var unknownId = Guid.NewGuid();
        var response = await _client.PostAsJsonAsync(
            $"/api/v1/admin/payments/{unknownId}/refund",
            new RefundPaymentRequest("Refund for nonexistent payment"));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        problem.Should().NotBeNull();
        problem!.Title.Should().Be("Payment.NotFound");
    }

    [Fact]
    public async Task Refund_UserWithPaymentsWrite_ButNotPaymentsRefund_Returns403Forbidden()
    {
        var token = GeneratePaymentsWriteOnlyJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var (enrollment, _) = await SeedEnrollmentWithInstallmentsAsync(EnrollmentStatus.Active, 1000m);

        var payReq = new RecordPaymentRequest(Amount: 1000m);
        var payResponse = await _client.PostAsJsonAsync($"/api/v1/admin/enrollments/{enrollment.Id}/payments", payReq);
        payResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var payResult = await payResponse.Content.ReadFromJsonAsync<RecordCashPaymentResult>();
        var paymentId = payResult!.Payment.Id;

        // Attempt refund with write-only token (lacks payments.refund permission)
        var refundResponse = await _client.PostAsJsonAsync(
            $"/api/v1/admin/payments/{paymentId}/refund",
            new RefundPaymentRequest("Unauthorized refund attempt"));

        refundResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Refund_ReasonRequired_Returns400BadRequest()
    {
        var token = GenerateAdminRefundJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var dummyId = Guid.NewGuid();

        // 1. Empty reason
        var resEmpty = await _client.PostAsJsonAsync(
            $"/api/v1/admin/payments/{dummyId}/refund",
            new RefundPaymentRequest(""));
        resEmpty.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var problemEmpty = await resEmpty.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        problemEmpty.Should().NotBeNull();
        problemEmpty!.Errors.Keys.Should().Contain(k => k.Equals("Reason", StringComparison.OrdinalIgnoreCase));

        // 2. Reason > 500 characters
        var longReason = new string('A', 501);
        var resLong = await _client.PostAsJsonAsync(
            $"/api/v1/admin/payments/{dummyId}/refund",
            new RefundPaymentRequest(longReason));
        resLong.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var problemLong = await resLong.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        problemLong.Should().NotBeNull();
        problemLong!.Errors.Keys.Should().Contain(k => k.Equals("Reason", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Refund_GatewayPayment_ReturnsPaymentRefundNotSupported()
    {
        var token = GenerateAdminRefundJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var (enrollment, _) = await SeedEnrollmentWithInstallmentsAsync(EnrollmentStatus.Active, 1000m);

        // Seed a Gateway payment directly in DB
        Guid gatewayPaymentId;
        using (var setupScope = factory.Services.CreateScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var payment = await EnrollmentTestData.SeedPaymentAsync(
                db,
                enrollment.Id,
                amount: 1000m,
                method: PaymentMethod.Gateway,
                status: PaymentStatus.Completed);
            gatewayPaymentId = payment.Id;
        }

        var response = await _client.PostAsJsonAsync(
            $"/api/v1/admin/payments/{gatewayPaymentId}/refund",
            new RefundPaymentRequest("Attempting gateway refund"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        problem.Should().NotBeNull();
        problem!.Title.Should().Be("Payment.RefundNotSupported");
    }

    [Fact]
    public async Task Refund_AnonymousUser_Returns401Unauthorized()
    {
        _client.DefaultRequestHeaders.Authorization = null;

        var dummyId = Guid.NewGuid();
        var response = await _client.PostAsJsonAsync(
            $"/api/v1/admin/payments/{dummyId}/refund",
            new RefundPaymentRequest("Anonymous refund"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}

using Eleven.Domain.Entities;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Identity;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Api.IntegrationTests.Helpers;

public static class EnrollmentTestData
{
    public static async Task<ApplicationUser> SeedStudentUserAsync(
        ElevenDbContext db,
        string email = "student@eleven.academy",
        CancellationToken ct = default)
    {
        var existing = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        if (existing is not null)
        {
            return existing;
        }

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            NormalizedUserName = email.ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            EmailConfirmed = true,
            FirstName = "Test",
            LastName = "Student",
            SecurityStamp = Guid.NewGuid().ToString()
        };

        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        return user;
    }

    public static async Task<Enrollment> SeedEnrollmentAsync(
        ElevenDbContext db,
        Guid studentId,
        Guid cohortId,
        Guid planId,
        EnrollmentStatus status = EnrollmentStatus.Active,
        SnapshotPriceData? priceData = null,
        DateTimeOffset? enrolledAt = null,
        CancellationToken ct = default)
    {
        priceData ??= new SnapshotPriceData(
            planType: PricingPlanType.Full,
            subtotal: 1000m,
            appliedDiscounts: Array.Empty<AppliedDiscount>(),
            total: 1000m,
            installments: new[] { 1000m },
            currency: "EGP",
            calculatedAt: DateTimeOffset.UtcNow);

        var enrollment = new Enrollment
        {
            Id = Guid.NewGuid(),
            StudentId = studentId,
            CohortId = cohortId,
            PlanId = planId,
            Status = status,
            SnapshotPriceData = priceData,
            EnrolledAt = enrolledAt ?? DateTimeOffset.UtcNow
        };

        db.Enrollments.Add(enrollment);
        await db.SaveChangesAsync(ct);
        return enrollment;
    }

    public static async Task<Installment> SeedInstallmentAsync(
        ElevenDbContext db,
        Guid enrollmentId,
        int sequence = 1,
        DateOnly? dueDate = null,
        decimal amount = 1000m,
        decimal paidAmount = 0m,
        InstallmentStatus status = InstallmentStatus.Pending,
        CancellationToken ct = default)
    {
        var installment = new Installment
        {
            Id = Guid.NewGuid(),
            EnrollmentId = enrollmentId,
            Sequence = sequence,
            DueDate = dueDate ?? DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30)),
            Amount = amount,
            PaidAmount = paidAmount,
            Status = status,
            CreatedAt = DateTimeOffset.UtcNow
        };

        db.Installments.Add(installment);
        await db.SaveChangesAsync(ct);
        return installment;
    }

    public static async Task<Payment> SeedPaymentAsync(
        ElevenDbContext db,
        Guid enrollmentId,
        decimal amount = 1000m,
        PaymentMethod method = PaymentMethod.Cash,
        PaymentStatus status = PaymentStatus.Completed,
        DateTimeOffset? receivedAt = null,
        string? clientRequestId = null,
        CancellationToken ct = default)
    {
        var payment = new Payment
        {
            Id = Guid.NewGuid(),
            EnrollmentId = enrollmentId,
            Amount = amount,
            Method = method,
            Status = status,
            ReceivedAt = receivedAt ?? DateTimeOffset.UtcNow,
            ClientRequestId = clientRequestId,
            CreatedAt = DateTimeOffset.UtcNow
        };

        db.Payments.Add(payment);
        await db.SaveChangesAsync(ct);
        return payment;
    }

    public static async Task<PaymentAllocation> SeedPaymentAllocationAsync(
        ElevenDbContext db,
        Guid paymentId,
        Guid installmentId,
        decimal amount,
        CancellationToken ct = default)
    {
        var allocation = new PaymentAllocation
        {
            Id = Guid.NewGuid(),
            PaymentId = paymentId,
            InstallmentId = installmentId,
            Amount = amount
        };

        db.PaymentAllocations.Add(allocation);
        await db.SaveChangesAsync(ct);
        return allocation;
    }

    public static async Task<DiscountRedemption> SeedDiscountRedemptionAsync(
        ElevenDbContext db,
        Guid discountId,
        Guid studentId,
        Guid enrollmentId,
        DateTimeOffset? redeemedAt = null,
        CancellationToken ct = default)
    {
        var redemption = new DiscountRedemption
        {
            Id = Guid.NewGuid(),
            DiscountId = discountId,
            StudentId = studentId,
            EnrollmentId = enrollmentId,
            RedeemedAt = redeemedAt ?? DateTimeOffset.UtcNow
        };

        db.DiscountRedemptions.Add(redemption);
        await db.SaveChangesAsync(ct);
        return redemption;
    }
}


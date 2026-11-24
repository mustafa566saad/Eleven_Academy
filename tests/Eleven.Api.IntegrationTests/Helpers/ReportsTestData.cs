using Eleven.Domain.Attendance;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Identity;
using Eleven.Infrastructure.Persistence;

namespace Eleven.Api.IntegrationTests.Helpers;

public static class ReportsTestData
{
    public static async Task<Course> SeedCourseAsync(
        ElevenDbContext db,
        string slug,
        string? titleEn = "Test Course EN",
        string? titleAr = "دورة تجريبية",
        bool isPublished = true,
        bool isDeleted = false,
        CancellationToken ct = default)
    {
        var course = new Course
        {
            Id = Guid.NewGuid(),
            Slug = slug,
            IsPublished = isPublished,
            IsDeleted = isDeleted,
            DeletedAt = isDeleted ? DateTimeOffset.UtcNow : null,
            CreatedAt = DateTimeOffset.UtcNow
        };

        if (!string.IsNullOrWhiteSpace(titleAr))
        {
            course.Translations.Add(new CourseTranslation
            {
                Id = Guid.NewGuid(),
                CourseId = course.Id,
                LanguageCode = "ar",
                Title = titleAr
            });
        }

        if (!string.IsNullOrWhiteSpace(titleEn))
        {
            course.Translations.Add(new CourseTranslation
            {
                Id = Guid.NewGuid(),
                CourseId = course.Id,
                LanguageCode = "en",
                Title = titleEn
            });
        }

        db.Courses.Add(course);
        await db.SaveChangesAsync(ct);
        return course;
    }

    public static async Task<Cohort> SeedCohortAsync(
        ElevenDbContext db,
        Guid courseId,
        string code,
        CohortStatus status = CohortStatus.Open,
        int? capacity = 20,
        int enrolledCount = 0,
        DateOnly? startDate = null,
        DateOnly? endDate = null,
        bool isDeleted = false,
        CancellationToken ct = default)
    {
        var cohort = new Cohort
        {
            Id = Guid.NewGuid(),
            CourseId = courseId,
            Code = code,
            Status = status,
            Capacity = capacity,
            StartDate = startDate ?? new DateOnly(2026, 1, 1),
            EndDate = endDate ?? new DateOnly(2026, 6, 1),
            IsDeleted = isDeleted,
            DeletedAt = isDeleted ? DateTimeOffset.UtcNow : null,
            CreatedAt = DateTimeOffset.UtcNow
        };

        db.Cohorts.Add(cohort);
        if (enrolledCount != 0)
        {
            db.Entry(cohort).Property(c => c.EnrolledCount).CurrentValue = enrolledCount;
        }

        await db.SaveChangesAsync(ct);
        return cohort;
    }

    public static async Task<PricingPlan> SeedPricingPlanAsync(
        ElevenDbContext db,
        Guid courseId,
        decimal price = 1000m,
        PricingPlanType type = PricingPlanType.Full,
        int installmentsCount = 1,
        CancellationToken ct = default)
    {
        var plan = new PricingPlan
        {
            Id = Guid.NewGuid(),
            CourseId = courseId,
            Type = type,
            Price = price,
            InstallmentsCount = installmentsCount,
            IsActive = true
        };

        db.PricingPlans.Add(plan);
        await db.SaveChangesAsync(ct);
        return plan;
    }

    public static async Task<ApplicationUser> SeedStudentAsync(
        ElevenDbContext db,
        string email,
        string firstName = "Report",
        string lastName = "Student",
        string? phone = "+201000000001",
        bool isActive = true,
        bool isDeleted = false,
        CancellationToken ct = default)
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            NormalizedUserName = email.ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            EmailConfirmed = true,
            FirstName = firstName,
            LastName = lastName,
            Phone = phone,
            PhoneNumber = phone,
            IsActive = isActive,
            IsDeleted = isDeleted,
            DeletedAt = isDeleted ? DateTimeOffset.UtcNow : null,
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
        DateTimeOffset? enrolledAt = null,
        decimal total = 1000m,
        bool isDeleted = false,
        CancellationToken ct = default)
    {
        var priceData = new SnapshotPriceData(
            planType: PricingPlanType.Full,
            subtotal: total,
            appliedDiscounts: Array.Empty<AppliedDiscount>(),
            total: total,
            installments: new[] { total },
            currency: "EGP",
            calculatedAt: enrolledAt ?? DateTimeOffset.UtcNow);

        var enrollment = new Enrollment
        {
            Id = Guid.NewGuid(),
            StudentId = studentId,
            CohortId = cohortId,
            PlanId = planId,
            Status = status,
            SnapshotPriceData = priceData,
            EnrolledAt = enrolledAt ?? DateTimeOffset.UtcNow,
            CancelledAt = status == EnrollmentStatus.Cancelled ? (enrolledAt ?? DateTimeOffset.UtcNow) : null,
            IsDeleted = isDeleted,
            DeletedAt = isDeleted ? DateTimeOffset.UtcNow : null
        };

        db.Enrollments.Add(enrollment);
        await db.SaveChangesAsync(ct);
        return enrollment;
    }

    public static async Task<Installment> SeedInstallmentAsync(
        ElevenDbContext db,
        Guid enrollmentId,
        int sequence,
        DateOnly dueDate,
        decimal amount,
        decimal paidAmount = 0m,
        InstallmentStatus status = InstallmentStatus.Pending,
        CancellationToken ct = default)
    {
        var installment = new Installment
        {
            Id = Guid.NewGuid(),
            EnrollmentId = enrollmentId,
            Sequence = sequence,
            DueDate = dueDate,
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
        decimal amount,
        DateTimeOffset receivedAt,
        PaymentStatus status = PaymentStatus.Completed,
        PaymentMethod method = PaymentMethod.Cash,
        DateTimeOffset? refundedAt = null,
        string? refundReason = null,
        CancellationToken ct = default)
    {
        var payment = new Payment
        {
            Id = Guid.NewGuid(),
            EnrollmentId = enrollmentId,
            Amount = amount,
            Method = method,
            Status = status,
            ReceivedAt = receivedAt,
            RefundedAt = status == PaymentStatus.Refunded ? (refundedAt ?? receivedAt.AddHours(1)) : null,
            RefundReason = status == PaymentStatus.Refunded ? (refundReason ?? "Test refund") : null,
            CreatedAt = receivedAt
        };

        db.Payments.Add(payment);
        await db.SaveChangesAsync(ct);
        return payment;
    }

    public static Task<Session> SeedSessionAsync(
        ElevenDbContext db,
        Guid cohortId,
        SessionType type,
        DateTimeOffset startsAt,
        DateTimeOffset? endsAt = null,
        string title = "Report Session",
        int displayOrder = 1,
        CancellationToken ct = default) =>
        AttendanceTestData.SeedSessionAsync(db, cohortId, type, startsAt, endsAt, title, displayOrder, ct);

    public static Task<AttendanceRecord> SeedAttendanceAsync(
        ElevenDbContext db,
        Guid sessionId,
        Guid studentId,
        AttendanceStatus status,
        string markedBy = "instructor",
        DateTimeOffset? markedAt = null,
        CancellationToken ct = default) =>
        AttendanceTestData.SeedRecordAsync(db, sessionId, studentId, status, markedBy: markedBy, markedAt: markedAt, ct: ct);
}

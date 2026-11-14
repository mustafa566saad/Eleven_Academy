using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Enrollments.DTOs;
using Eleven.Domain.Common;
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
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Eleven.Api.IntegrationTests.Enrollments;

public class EnrollmentCreationIntegrationTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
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

    private static async Task<PricingPlan> CreatePlanAsync(
        ElevenDbContext db,
        Guid courseId,
        PricingPlanType type,
        decimal price,
        int installmentsCount = 1)
    {
        var plan = new PricingPlan
        {
            Id = Guid.NewGuid(),
            CourseId = courseId,
            Name = $"{type} Plan",
            Type = type,
            Price = price,
            InstallmentsCount = installmentsCount,
            IsActive = true
        };
        db.PricingPlans.Add(plan);
        await db.SaveChangesAsync();
        return plan;
    }

    private static async Task<Discount> CreateDiscountAsync(
        ElevenDbContext db,
        string? code = null,
        DiscountType type = DiscountType.Percentage,
        decimal value = 10m,
        DiscountScope scope = DiscountScope.All,
        Guid? scopeEntityId = null,
        int? globalLimit = null,
        int? perUserLimit = null,
        bool isActive = true,
        DateTimeOffset? startsAt = null,
        DateTimeOffset? endsAt = null,
        StackingPolicy stacking = StackingPolicy.Stackable)
    {
        var discount = new Discount
        {
            Id = Guid.NewGuid(),
            Code = code,
            Name = code ?? "Automatic Discount",
            Type = type,
            Value = value,
            Scope = scope,
            ScopeEntityId = scopeEntityId,
            GlobalLimit = globalLimit,
            PerUserLimit = perUserLimit,
            IsActive = isActive,
            StartsAt = startsAt,
            EndsAt = endsAt,
            Stacking = stacking
        };
        db.Discounts.Add(discount);
        await db.SaveChangesAsync();
        return discount;
    }

    [Fact]
    public async Task CreateAsync_FullPlan_HappyPath_CreatesEnrollmentAndOneInstallment()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<IEnrollmentService>();

        var student = await CreateStudentUserAsync(db, $"student_full_{Guid.NewGuid():N}@eleven.academy");
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"course_full_{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"COH_{Guid.NewGuid():N}"[..12], status: CohortStatus.Open, capacity: 10);
        var plan = await CreatePlanAsync(db, course.Id, PricingPlanType.Full, 1500m, installmentsCount: 1);

        var firstDueDate = new DateOnly(2026, 12, 1);
        var request = new CreateEnrollmentRequest(
            StudentId: student.Id,
            CohortId: cohort.Id,
            PlanId: plan.Id,
            FirstDueDate: firstDueDate,
            Notes: "Full plan test enrollment");

        var result = await service.CreateAsync(request);

        result.IsSuccess.Should().BeTrue();
        var dto = result.Value;
        dto.Status.Should().Be(EnrollmentStatus.Active);
        dto.TotalAmount.Should().Be(1500m);
        dto.PaidAmount.Should().Be(0m);
        dto.Outstanding.Should().Be(1500m);
        dto.Notes.Should().Be("Full plan test enrollment");
        dto.Installments.Should().HaveCount(1);
        dto.Installments[0].Sequence.Should().Be(1);
        dto.Installments[0].Amount.Should().Be(1500m);
        dto.Installments[0].PaidAmount.Should().Be(0m);
        dto.Installments[0].DueDate.Should().Be(firstDueDate);
        dto.Installments[0].Status.Should().Be(InstallmentStatus.Pending);

        // Verify seat count incremented in DB
        using var verifyScope = factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var updatedCohort = await verifyDb.Cohorts.FirstAsync(c => c.Id == cohort.Id);
        updatedCohort.EnrolledCount.Should().Be(1);

        // Verify snapshot price data saved in DB
        var savedEnrollment = await verifyDb.Enrollments.FirstAsync(e => e.Id == dto.Id);
        savedEnrollment.SnapshotPriceData.Should().NotBeNull();
        savedEnrollment.SnapshotPriceData.Total.Should().Be(1500m);
        savedEnrollment.SnapshotPriceData.PlanType.Should().Be(PricingPlanType.Full);
        savedEnrollment.SnapshotPriceData.Currency.Should().Be("EGP");
    }

    [Fact]
    public async Task CreateAsync_MonthlyPlan_HappyPath_CreatesMultipleInstallmentsWithMonthlyDueDates()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<IEnrollmentService>();

        var student = await CreateStudentUserAsync(db, $"student_monthly_{Guid.NewGuid():N}@eleven.academy");
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"course_monthly_{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"COH_{Guid.NewGuid():N}"[..12], status: CohortStatus.Open, capacity: 10);
        var plan = await CreatePlanAsync(db, course.Id, PricingPlanType.Monthly, 3000m, installmentsCount: 3);

        var firstDueDate = new DateOnly(2026, 1, 31);
        var request = new CreateEnrollmentRequest(
            StudentId: student.Id,
            CohortId: cohort.Id,
            PlanId: plan.Id,
            FirstDueDate: firstDueDate);

        var result = await service.CreateAsync(request);

        result.IsSuccess.Should().BeTrue();
        var dto = result.Value;
        dto.Installments.Should().HaveCount(3);
        dto.Installments[0].Sequence.Should().Be(1);
        dto.Installments[0].DueDate.Should().Be(new DateOnly(2026, 1, 31));
        dto.Installments[1].Sequence.Should().Be(2);
        dto.Installments[1].DueDate.Should().Be(new DateOnly(2026, 2, 28)); // clamped
        dto.Installments[2].Sequence.Should().Be(3);
        dto.Installments[2].DueDate.Should().Be(new DateOnly(2026, 3, 31)); // restored to 31
        dto.Installments.Sum(i => i.Amount).Should().Be(3000m);
    }

    [Fact]
    public async Task CreateAsync_DiscountApplied_CreatesDiscountRedemptions()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<IEnrollmentService>();

        var student = await CreateStudentUserAsync(db, $"student_disc_{Guid.NewGuid():N}@eleven.academy");
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"course_disc_{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"COH_{Guid.NewGuid():N}"[..12], status: CohortStatus.Open, capacity: 10);
        var plan = await CreatePlanAsync(db, course.Id, PricingPlanType.Full, 1000m);

        var couponCode = $"SAVE20_{Guid.NewGuid():N}"[..10].ToUpperInvariant();
        var discount = await CreateDiscountAsync(db, code: couponCode, type: DiscountType.Percentage, value: 20m);

        var request = new CreateEnrollmentRequest(
            StudentId: student.Id,
            CohortId: cohort.Id,
            PlanId: plan.Id,
            CouponCodes: [couponCode]);

        var result = await service.CreateAsync(request);

        result.IsSuccess.Should().BeTrue();
        var dto = result.Value;
        dto.TotalAmount.Should().Be(800m);
        dto.SnapshotPriceData.AppliedDiscounts.Should().HaveCount(1);

        using var verifyScope = factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var redemptions = await verifyDb.DiscountRedemptions
            .Where(r => r.EnrollmentId == dto.Id)
            .ToListAsync();

        redemptions.Should().HaveCount(1);
        redemptions[0].DiscountId.Should().Be(discount.Id);
        redemptions[0].StudentId.Should().Be(student.Id);
    }

    [Fact]
    public async Task CreateAsync_CohortFull_LeavesNoEnrollmentAndEnrolledCountUnchanged()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<IEnrollmentService>();

        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"course_fullcap_{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"COH_{Guid.NewGuid():N}"[..12], status: CohortStatus.Open, capacity: 1);
        var plan = await CreatePlanAsync(db, course.Id, PricingPlanType.Full, 1000m);

        var student1 = await CreateStudentUserAsync(db, $"student1_cap_{Guid.NewGuid():N}@eleven.academy");
        var student2 = await CreateStudentUserAsync(db, $"student2_cap_{Guid.NewGuid():N}@eleven.academy");

        // 1st student takes the only seat
        var res1 = await service.CreateAsync(new CreateEnrollmentRequest(student1.Id, cohort.Id, plan.Id));
        res1.IsSuccess.Should().BeTrue();

        // 2nd student attempts to enroll
        var res2 = await service.CreateAsync(new CreateEnrollmentRequest(student2.Id, cohort.Id, plan.Id));
        res2.IsSuccess.Should().BeFalse();
        res2.Error.Code.Should().Be("Cohort.AtCapacity");

        using var verifyScope = factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var enrollmentsCount = await verifyDb.Enrollments.CountAsync(e => e.CohortId == cohort.Id);
        enrollmentsCount.Should().Be(1);

        var finalCohort = await verifyDb.Cohorts.FirstAsync(c => c.Id == cohort.Id);
        finalCohort.EnrolledCount.Should().Be(1);
    }

    [Fact]
    public async Task CreateAsync_RejectedCoupon_RollsBackTransaction()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<IEnrollmentService>();

        var student = await CreateStudentUserAsync(db, $"student_rej_{Guid.NewGuid():N}@eleven.academy");
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"course_rej_{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"COH_{Guid.NewGuid():N}"[..12], status: CohortStatus.Open, capacity: 5);
        var plan = await CreatePlanAsync(db, course.Id, PricingPlanType.Full, 1000m);

        var couponCode = $"INACT_{Guid.NewGuid():N}"[..10].ToUpperInvariant();
        await CreateDiscountAsync(db, code: couponCode, isActive: false);

        var request = new CreateEnrollmentRequest(
            StudentId: student.Id,
            CohortId: cohort.Id,
            PlanId: plan.Id,
            CouponCodes: [couponCode]);

        var result = await service.CreateAsync(request);

        result.IsSuccess.Should().BeFalse();
        result.Error.Code.Should().Be("Enrollment.CouponRejected");
        result.Error.Description.Should().Contain("Inactive");

        using var verifyScope = factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var enrollmentExists = await verifyDb.Enrollments.AnyAsync(e => e.StudentId == student.Id && e.CohortId == cohort.Id);
        enrollmentExists.Should().BeFalse();

        var finalCohort = await verifyDb.Cohorts.FirstAsync(c => c.Id == cohort.Id);
        finalCohort.EnrolledCount.Should().Be(0);

        var redemptionsExist = await verifyDb.DiscountRedemptions.AnyAsync(r => r.StudentId == student.Id);
        redemptionsExist.Should().BeFalse();
    }

    [Fact]
    public async Task CreateAsync_GlobalDiscountLimitAcrossTwoStudents_EnforcesLimit()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<IEnrollmentService>();

        var student1 = await CreateStudentUserAsync(db, $"student1_gl_{Guid.NewGuid():N}@eleven.academy");
        var student2 = await CreateStudentUserAsync(db, $"student2_gl_{Guid.NewGuid():N}@eleven.academy");
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"course_gl_{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"COH_{Guid.NewGuid():N}"[..12], status: CohortStatus.Open, capacity: 5);
        var plan = await CreatePlanAsync(db, course.Id, PricingPlanType.Full, 1000m);

        var couponCode = $"GLOB1_{Guid.NewGuid():N}"[..10].ToUpperInvariant();
        await CreateDiscountAsync(db, code: couponCode, globalLimit: 1, type: DiscountType.FixedAmount, value: 100m);

        // Student 1 succeeds
        var res1 = await service.CreateAsync(new CreateEnrollmentRequest(student1.Id, cohort.Id, plan.Id, CouponCodes: [couponCode]));
        res1.IsSuccess.Should().BeTrue();

        // Student 2 fails with global limit reached
        var res2 = await service.CreateAsync(new CreateEnrollmentRequest(student2.Id, cohort.Id, plan.Id, CouponCodes: [couponCode]));
        res2.IsSuccess.Should().BeFalse();
        res2.Error.Code.Should().Be("Enrollment.CouponRejected");
        res2.Error.Description.Should().Contain("GlobalLimitReached");

        using var verifyScope = factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var s2Enrolled = await verifyDb.Enrollments.AnyAsync(e => e.StudentId == student2.Id && e.CohortId == cohort.Id);
        s2Enrolled.Should().BeFalse();
    }

    [Fact]
    public async Task CreateAsync_PerStudentLimit_EnforcesPerStudentLimit()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<IEnrollmentService>();

        var student1 = await CreateStudentUserAsync(db, $"student1_usr_{Guid.NewGuid():N}@eleven.academy");
        var student2 = await CreateStudentUserAsync(db, $"student2_usr_{Guid.NewGuid():N}@eleven.academy");

        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"course_usr_{Guid.NewGuid():N}");
        var cohort1 = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"COH1_{Guid.NewGuid():N}"[..12], status: CohortStatus.Open, capacity: 5);
        var cohort2 = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"COH2_{Guid.NewGuid():N}"[..12], status: CohortStatus.Open, capacity: 5);
        var plan = await CreatePlanAsync(db, course.Id, PricingPlanType.Full, 1000m);

        var couponCode = $"USR1_{Guid.NewGuid():N}"[..10].ToUpperInvariant();
        await CreateDiscountAsync(db, code: couponCode, perUserLimit: 1, globalLimit: 10, type: DiscountType.FixedAmount, value: 50m);

        // Student 1 uses coupon in cohort 1 -> succeeds
        var res1 = await service.CreateAsync(new CreateEnrollmentRequest(student1.Id, cohort1.Id, plan.Id, CouponCodes: [couponCode]));
        res1.IsSuccess.Should().BeTrue();

        // Student 1 attempts to reuse coupon in cohort 2 -> fails (UserLimitReached)
        var res2 = await service.CreateAsync(new CreateEnrollmentRequest(student1.Id, cohort2.Id, plan.Id, CouponCodes: [couponCode]));
        res2.IsSuccess.Should().BeFalse();
        res2.Error.Code.Should().Be("Enrollment.CouponRejected");
        res2.Error.Description.Should().Contain("UserLimitReached");

        // Student 2 uses coupon in cohort 2 -> succeeds (has not reached their per-user limit)
        var res3 = await service.CreateAsync(new CreateEnrollmentRequest(student2.Id, cohort2.Id, plan.Id, CouponCodes: [couponCode]));
        res3.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task CreateAsync_DuplicateActiveEnrollment_Returns409Conflict()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<IEnrollmentService>();

        var student = await CreateStudentUserAsync(db, $"student_dup_{Guid.NewGuid():N}@eleven.academy");
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"course_dup_{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"COH_{Guid.NewGuid():N}"[..12], status: CohortStatus.Open, capacity: 5);
        var plan = await CreatePlanAsync(db, course.Id, PricingPlanType.Full, 1000m);

        var res1 = await service.CreateAsync(new CreateEnrollmentRequest(student.Id, cohort.Id, plan.Id));
        res1.IsSuccess.Should().BeTrue();

        var res2 = await service.CreateAsync(new CreateEnrollmentRequest(student.Id, cohort.Id, plan.Id));
        res2.IsSuccess.Should().BeFalse();
        res2.Error.Type.Should().Be(ErrorType.Conflict);
        res2.Error.Code.Should().Be("Enrollment.AlreadyEnrolled");
    }

    [Fact]
    public async Task CreateAsync_ReenrollingAfterCancelled_Succeeds()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<IEnrollmentService>();
        var seatService = scope.ServiceProvider.GetRequiredService<ICohortSeatService>();

        var student = await CreateStudentUserAsync(db, $"student_cancel_{Guid.NewGuid():N}@eleven.academy");
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"course_cancel_{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"COH_{Guid.NewGuid():N}"[..12], status: CohortStatus.Open, capacity: 5);
        var plan = await CreatePlanAsync(db, course.Id, PricingPlanType.Full, 1000m);

        // 1. Initial enrollment
        var res1 = await service.CreateAsync(new CreateEnrollmentRequest(student.Id, cohort.Id, plan.Id));
        res1.IsSuccess.Should().BeTrue();

        // 2. Cancel the first enrollment and release seat
        var enrollment1 = await db.Enrollments.FirstAsync(e => e.Id == res1.Value.Id);
        enrollment1.Status = EnrollmentStatus.Cancelled;
        enrollment1.CancelledAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        await seatService.ReleaseSeatAsync(cohort.Id);

        // 3. Re-enrolling after Cancelled succeeds
        var res2 = await service.CreateAsync(new CreateEnrollmentRequest(student.Id, cohort.Id, plan.Id));
        res2.IsSuccess.Should().BeTrue();
        res2.Value.Id.Should().NotBe(res1.Value.Id);
        res2.Value.Status.Should().Be(EnrollmentStatus.Active);

        // Verify in DB that two enrollments exist: one Cancelled, one Active
        using var verifyScope = factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var enrollments = await verifyDb.Enrollments
            .Where(e => e.StudentId == student.Id && e.CohortId == cohort.Id)
            .OrderBy(e => e.EnrolledAt)
            .ToListAsync();

        enrollments.Should().HaveCount(2);
        enrollments.Should().ContainSingle(e => e.Status == EnrollmentStatus.Cancelled);
        enrollments.Should().ContainSingle(e => e.Status == EnrollmentStatus.Active);
    }

    [Fact]
    public async Task CreateAsync_NonStudentUser_ClosedCohort_AndPlanOfAnotherCourse_AreRejected()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<IEnrollmentService>();

        var courseA = await CatalogTestData.SeedCourseAsync(db, slug: $"courseA_{Guid.NewGuid():N}");
        var courseB = await CatalogTestData.SeedCourseAsync(db, slug: $"courseB_{Guid.NewGuid():N}");
        var openCohort = await CatalogTestData.SeedCohortAsync(db, courseA.Id, code: $"COH_OP_{Guid.NewGuid():N}"[..12], status: CohortStatus.Open);
        var closedCohort = await CatalogTestData.SeedCohortAsync(db, courseA.Id, code: $"COH_CL_{Guid.NewGuid():N}"[..12], status: CohortStatus.Completed);

        var planA = await CreatePlanAsync(db, courseA.Id, PricingPlanType.Full, 1000m);
        var planB = await CreatePlanAsync(db, courseB.Id, PricingPlanType.Full, 1000m);

        var student = await CreateStudentUserAsync(db, $"student_valid_{Guid.NewGuid():N}@eleven.academy");

        // 1. Non-student user (user exists but lacks Student role)
        var nonStudentUser = await EnrollmentTestData.SeedStudentUserAsync(db, $"non_student_{Guid.NewGuid():N}@eleven.academy");
        var resNonStudent = await service.CreateAsync(new CreateEnrollmentRequest(nonStudentUser.Id, openCohort.Id, planA.Id));
        resNonStudent.IsSuccess.Should().BeFalse();
        resNonStudent.Error.Code.Should().Be("Enrollment.NotAStudent");

        // 2. Closed cohort
        var resClosed = await service.CreateAsync(new CreateEnrollmentRequest(student.Id, closedCohort.Id, planA.Id));
        resClosed.IsSuccess.Should().BeFalse();
        resClosed.Error.Code.Should().Be("Cohort.NotOpen");

        // 3. Plan of another course
        var resMismatch = await service.CreateAsync(new CreateEnrollmentRequest(student.Id, openCohort.Id, planB.Id));
        resMismatch.IsSuccess.Should().BeFalse();
        resMismatch.Error.Code.Should().Be("PricingPlan.Mismatch");
    }

    [Fact]
    public async Task CreateAsync_TenParallelCreationsOnCapacityThree_GivesExactlyThreeSuccesses()
    {
        const int capacity = 3;
        const int totalStudents = 10;

        Guid cohortId;
        Guid planId;
        var studentIds = new List<Guid>();

        // Setup cohort with capacity = 3 and 10 distinct students
        using (var setupScope = factory.Services.CreateScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var course = await CatalogTestData.SeedCourseAsync(db, slug: $"course_par_{Guid.NewGuid():N}");
            var cohort = await CatalogTestData.SeedCohortAsync(
                db,
                course.Id,
                code: $"COH_PAR_{Guid.NewGuid():N}"[..12],
                enrolledCount: 0,
                status: CohortStatus.Open,
                capacity: capacity);
            cohortId = cohort.Id;

            var plan = await CreatePlanAsync(db, course.Id, PricingPlanType.Full, 1000m);
            planId = plan.Id;

            for (int i = 0; i < totalStudents; i++)
            {
                var s = await CreateStudentUserAsync(db, $"student_par_{i}_{Guid.NewGuid():N}@eleven.academy");
                studentIds.Add(s.Id);
            }
        }

        // Run 10 parallel enrollment requests, each in its own DI scope
        var tasks = studentIds.Select(async sId =>
        {
            using var scope = factory.Services.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<IEnrollmentService>();
            return await service.CreateAsync(new CreateEnrollmentRequest(sId, cohortId, planId));
        }).ToArray();

        var results = await Task.WhenAll(tasks);

        var successes = results.Count(r => r.IsSuccess);
        var failures = results.Count(r => !r.IsSuccess);

        successes.Should().Be(capacity, "exactly 3 enrollments must succeed on capacity 3");
        failures.Should().Be(totalStudents - capacity, "the remaining 7 enrollments must fail");

        // Verify in DB that cohort EnrolledCount is exactly 3 and exactly 3 enrollments exist
        using (var verifyScope = factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var cohort = await verifyDb.Cohorts.FirstAsync(c => c.Id == cohortId);
            cohort.EnrolledCount.Should().Be(capacity);

            var enrollmentsCount = await verifyDb.Enrollments.CountAsync(e => e.CohortId == cohortId);
            enrollmentsCount.Should().Be(capacity);
        }
    }
}

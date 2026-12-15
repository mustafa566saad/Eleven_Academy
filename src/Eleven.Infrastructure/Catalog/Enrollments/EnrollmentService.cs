using Eleven.Domain.Admissions;
using Eleven.Infrastructure.Catalog.Admissions;
using System.Data;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Application.Enrollments.DTOs;
using Eleven.Application.Enrollments.Mappers;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Catalog.Enrollments;

public class EnrollmentService(
    ElevenDbContext dbContext,
    ICohortSeatService cohortSeatService,
    IPricingInputBuilder pricingInputBuilder,
    IDateTimeProvider dateTimeProvider,
    IOptions<AcademyOptions> academyOptions,
    ILogger<EnrollmentService> logger) : IEnrollmentService
{
    public async Task<Result<EnrollmentDetailDto>> CreateAsync(
        CreateEnrollmentRequest request,
        CancellationToken cancellationToken = default)
    {
        // 2. Begin transaction at IsolationLevel.Serializable using execution strategy
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();
        return await executionStrategy.ExecuteAsync(async () =>
        {
            dbContext.ChangeTracker.Clear();
            await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

            try
            {
                var now = dateTimeProvider.UtcNowOffset;
                var tz = academyOptions.Value.GetTimeZoneInfo();
                var today = AcademyDate.Today(now, tz);

                await dbContext.LockAsync(cancellationToken);
                now = dateTimeProvider.UtcNowOffset;
                // Recheck eligibility after acquiring the shared admission lock.
                // Student exists, is active, has Student role
                var student = await dbContext.Users
                    .AsNoTracking()
                    .FirstOrDefaultAsync(u => u.Id == request.StudentId, cancellationToken);

                if (student is null)
                {
                    return Result.Failure<EnrollmentDetailDto>(
                        Error.NotFound("Student.NotFound", $"Student with ID '{request.StudentId}' was not found."));
                }

                if (!student.IsActive)
                {
                    return Result.Failure<EnrollmentDetailDto>(
                        Error.Validation("Student.Inactive", "Student account is inactive."));
                }

                var isStudent = await (from ur in dbContext.UserRoles
                                       join r in dbContext.Roles on ur.RoleId equals r.Id
                                       where ur.UserId == student.Id && r.Name == Roles.Student
                                       select ur).AnyAsync(cancellationToken);

                if (!isStudent)
                {
                    return Result.Failure<EnrollmentDetailDto>(
                        Error.Validation("Enrollment.NotAStudent", "User does not have the Student role."));
                }

                // Cohort exists and is Open
                var cohort = await dbContext.Cohorts
                    .AsNoTracking()
                    .FirstOrDefaultAsync(c => c.Id == request.CohortId, cancellationToken);

                if (cohort is null)
                {
                    return Result.Failure<EnrollmentDetailDto>(
                        Error.NotFound("Cohort.NotFound", $"Cohort with ID '{request.CohortId}' was not found."));
                }

                if (cohort.Status != CohortStatus.Open)
                {
                    return Result.Failure<EnrollmentDetailDto>(
                        Error.Validation("Cohort.NotOpen", $"Cohort is not open for enrollment (current status: {cohort.Status})."));
                }

                // Plan is active and belongs to the cohort's course
                var plan = await dbContext.PricingPlans
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.Id == request.PlanId, cancellationToken);

                if (plan is null)
                {
                    return Result.Failure<EnrollmentDetailDto>(
                        Error.NotFound("PricingPlan.NotFound", $"Pricing plan with ID '{request.PlanId}' was not found."));
                }

                if (!plan.IsActive)
                {
                    return Result.Failure<EnrollmentDetailDto>(
                        Error.Validation("PricingPlan.Inactive", "Pricing plan is not active."));
                }

                if (plan.CourseId != cohort.CourseId)
                {
                    return Result.Failure<EnrollmentDetailDto>(
                        Error.Validation("PricingPlan.Mismatch", "Pricing plan does not belong to the cohort's course."));
                }

                // Completed students retain access and still occupy the seat.
                var hasEnrollment = await dbContext.Enrollments
                    .AsNoTracking()
                    .AnyAsync(e => e.StudentId == request.StudentId &&
                                   e.CohortId == request.CohortId &&
                                   (e.Status != EnrollmentStatus.Cancelled),
                              cancellationToken);

                if (hasEnrollment)
                {
                    return Result.Failure<EnrollmentDetailDto>(
                        Error.Conflict("Enrollment.AlreadyEnrolled", "An active or suspended enrollment already exists for this student and cohort."));
                }


                if (await dbContext.RequestSeats.AnyAsync(x => x.CohortId == cohort.Id && x.StudentId == student.Id &&
                    x.Open && (x.Request.Status != EnrollmentRequestStatus.Approved || x.Request.Deadline > now), cancellationToken))
                    return Error.Conflict("Admission.Duplicate", "");
                if (await dbContext.RequestSeats.AnyAsync(x => x.CohortId == cohort.Id &&
                    x.Request.Status == EnrollmentRequestStatus.Waitlisted, cancellationToken))
                    return Error.Conflict("Admission.Queue", "");
                if (cohort.Capacity is int capacity && cohort.EnrolledCount + await dbContext.RequestSeats.CountAsync(x =>
                    x.CohortId == cohort.Id && x.Request.Status == EnrollmentRequestStatus.Approved &&
                    x.Request.Deadline > now, cancellationToken) >= capacity)
                    return Error.Conflict("Cohort.AtCapacity", "");

                var calculation = await pricingInputBuilder.CalculateAsync(plan, request.StudentId, request.CouponCodes,
                    now, cancellationToken, request.CohortId);
                if (calculation.IsFailure)
                    return calculation.Error.Code.StartsWith("Coupon.")
                        ? Error.Validation("Enrollment.CouponRejected", calculation.Error.Code)
                        : calculation.Error;
                var breakdown = calculation.Value;

                // 4. Reserve seat via ICohortSeatService
                var seatResult = await cohortSeatService.ReserveSeatAsync(request.CohortId, cancellationToken);
                if (seatResult.IsFailure)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return Result.Failure<EnrollmentDetailDto>(seatResult.Error);
                }

                // 5. Insert Enrollment, Installments, and DiscountRedemptions
                var snapshot = new SnapshotPriceData(
                    planType: breakdown.PlanType,
                    subtotal: breakdown.Subtotal,
                    appliedDiscounts: breakdown.Applied,
                    total: breakdown.Total,
                    installments: breakdown.Installments,
                    currency: breakdown.Currency,
                    calculatedAt: now);

                var enrollment = new Enrollment
                {
                    Id = Guid.NewGuid(),
                    StudentId = request.StudentId,
                    CohortId = request.CohortId,
                    PlanId = request.PlanId,
                    Status = EnrollmentStatus.Active,
                    SnapshotPriceData = snapshot,
                    EnrolledAt = now,
                    Notes = request.Notes
                };

                dbContext.Enrollments.Add(enrollment);

                var firstDue = request.FirstDueDate ?? today;
                var schedule = InstallmentScheduleGenerator.Generate(breakdown.Total == 0 ? [] : breakdown.Installments, firstDue);
                var installmentsList = new List<Installment>(schedule.Count);

                foreach (var item in schedule)
                {
                    var inst = new Installment
                    {
                        Id = Guid.NewGuid(),
                        EnrollmentId = enrollment.Id,
                        Sequence = item.Sequence,
                        DueDate = item.DueDate,
                        Amount = item.Amount,
                        PaidAmount = 0m,
                        Status = InstallmentStatus.Pending,
                        CreatedAt = now
                    };
                    installmentsList.Add(inst);
                    dbContext.Installments.Add(inst);
                }

                enrollment.Installments = installmentsList;

                foreach (var applied in breakdown.Applied)
                {
                    var redemption = new DiscountRedemption
                    {
                        Id = Guid.NewGuid(),
                        DiscountId = applied.Id,
                        StudentId = request.StudentId,
                        EnrollmentId = enrollment.Id,
                        AppliedAt = now, Code = applied.Code, Savings = applied.AmountOff,
                        RedeemedAt = now
                    };
                    dbContext.DiscountRedemptions.Add(redemption);
                }

                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                logger.LogInformation(
                    "Created enrollment {EnrollmentId} for student {StudentId} in cohort {CohortId} under plan {PlanId}",
                    enrollment.Id, enrollment.StudentId, enrollment.CohortId, enrollment.PlanId);

                return Result.Success(EnrollmentMapper.ToDetailDto(enrollment, today));
            }
            catch (Microsoft.Data.SqlClient.SqlException ex) when (ex.Number == 51001)
            {
                return Error.Conflict("Admission.Busy", "");
            }
            catch (DbUpdateConcurrencyException ex)
            {
                try { await transaction.RollbackAsync(cancellationToken); } catch { }
                logger.LogWarning(ex, "Concurrency conflict during enrollment creation for student {StudentId} in cohort {CohortId}", request.StudentId, request.CohortId);
                return Result.Failure<EnrollmentDetailDto>(
                    Error.Conflict("Enrollment.ConcurrencyConflict", "A concurrency conflict occurred while updating the enrollment."));
            }
            catch (DbUpdateException ex)
            {
                try { await transaction.RollbackAsync(cancellationToken); } catch { }

                if (ex.InnerException?.Message.Contains("IX_Enrollments_StudentId_CohortId") == true ||
                    ex.Message.Contains("IX_Enrollments_StudentId_CohortId") ||
                    ex.InnerException?.Message.Contains("duplicate key", StringComparison.OrdinalIgnoreCase) == true ||
                    ex.Message.Contains("duplicate key", StringComparison.OrdinalIgnoreCase))
                {
                    return Result.Failure<EnrollmentDetailDto>(
                        Error.Conflict("Enrollment.AlreadyEnrolled", "An active enrollment already exists for this student and cohort."));
                }

                logger.LogError(ex, "Failed to persist enrollment for student {StudentId} in cohort {CohortId}", request.StudentId, request.CohortId);
                throw;
            }
            catch (Exception ex)
            {
                try { await transaction.RollbackAsync(cancellationToken); } catch { }
                logger.LogError(ex, "Failed to create enrollment for student {StudentId} in cohort {CohortId}", request.StudentId, request.CohortId);
                throw;
            }
        });
    }
}

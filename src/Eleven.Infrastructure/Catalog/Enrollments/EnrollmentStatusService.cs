using System.Data;
using Eleven.Infrastructure.Catalog.Admissions;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Application.Enrollments.DTOs;
using Eleven.Application.Enrollments.Mappers;
using Eleven.Domain.Common;
using Eleven.Domain.Enrollments;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Catalog.Enrollments;

public class EnrollmentStatusService(
    ElevenDbContext dbContext,
    ICohortSeatService cohortSeatService,
    ICurrentUserService currentUserService,
    IDateTimeProvider dateTimeProvider,
    IOptions<AcademyOptions> academyOptions,
    ILogger<EnrollmentStatusService> logger) : IEnrollmentStatusService
{
    public async Task<Result<EnrollmentDetailDto>> ChangeStatusAsync(
        Guid enrollmentId,
        EnrollmentAction action,
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();
        return await executionStrategy.ExecuteAsync(async () =>
        {
            dbContext.ChangeTracker.Clear();
            await using var transaction = await dbContext.Database.BeginTransactionAsync(
                IsolationLevel.RepeatableRead,
                cancellationToken);

            try
            {
                await dbContext.LockAsync(cancellationToken);
                var now = dateTimeProvider.UtcNowOffset;
                var tz = academyOptions.Value.GetTimeZoneInfo();
                var today = AcademyDate.Today(now, tz);

                var enrollment = await dbContext.Enrollments
                    .Include(e => e.Installments)
                    .FirstOrDefaultAsync(e => e.Id == enrollmentId, cancellationToken);

                if (enrollment is null)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return Result.Failure<EnrollmentDetailDto>(
                        Error.NotFound("Enrollment.NotFound", $"Enrollment with ID '{enrollmentId}' was not found."));
                }

                if (enrollment.BillingEnrollmentId.HasValue) return Error.Conflict("Admission.Billing", "");
                var transitionResult = EnrollmentTransitions.Apply(enrollment.Status, action);
                if (transitionResult.IsFailure)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return Result.Failure<EnrollmentDetailDto>(transitionResult.Error);
                }

                var newStatus = transitionResult.Value;

                var linked = await dbContext.Enrollments.Where(e => e.BillingEnrollmentId == enrollmentId).ToListAsync(cancellationToken);
                foreach (var child in linked)
                {
                    child.Status = newStatus;
                    if (action != EnrollmentAction.Cancel) continue;
                    child.CancelledAt = now;
                    var released = await cohortSeatService.ReleaseSeatAsync(child.CohortId, cancellationToken);
                    if (released.IsFailure) return released.Error;
                    await AdmissionNotifications.Waiting(dbContext, [child.CohortId], now, cancellationToken);
                }

                if (action == EnrollmentAction.Cancel)
                {
                    var releaseResult = await cohortSeatService.ReleaseSeatAsync(enrollment.CohortId, cancellationToken);
                    if (releaseResult.IsFailure)
                    {
                        await transaction.RollbackAsync(cancellationToken);
                        return Result.Failure<EnrollmentDetailDto>(releaseResult.Error);
                    }

                    foreach (var installment in enrollment.Installments)
                    {
                        if (installment.Status != InstallmentStatus.Paid)
                        {
                            installment.Status = InstallmentStatus.Waived;
                            installment.UpdatedAt = now;
                        }
                    }

                    await Admissions.AdmissionNotifications.Waiting(dbContext, [enrollment.CohortId], now, cancellationToken);
                    enrollment.Status = EnrollmentStatus.Cancelled;
                    enrollment.CancelledAt = now;
                }
                else
                {
                    enrollment.Status = newStatus;
                }

                enrollment.UpdatedAt = now;
                enrollment.UpdatedBy = currentUserService.UserId?.ToString() ?? currentUserService.Email;

                if (!string.IsNullOrWhiteSpace(reason))
                {
                    var trimmed = reason.Trim();
                    enrollment.Notes = string.IsNullOrWhiteSpace(enrollment.Notes)
                        ? $"{action}: {trimmed}"
                        : $"{enrollment.Notes} | {action}: {trimmed}";
                }

                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                var detailDto = EnrollmentMapper.ToDetailDto(enrollment, today);
                return Result.Success(detailDto);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                await transaction.RollbackAsync(cancellationToken);
                logger.LogWarning(ex, "Concurrency conflict occurred while updating status for enrollment {EnrollmentId}", enrollmentId);
                return Result.Failure<EnrollmentDetailDto>(
                    Error.Conflict("Enrollment.ConcurrencyConflict", "A concurrency conflict occurred while updating the enrollment."));
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync(cancellationToken);
                logger.LogError(ex, "Error occurred while changing status for enrollment {EnrollmentId}", enrollmentId);
                throw;
            }
        });
    }
}

using System.Data;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Application.Payments.Refund;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Domain.Enrollments;
using Eleven.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Catalog.Payments;

public class PaymentRefundService(
    ElevenDbContext dbContext,
    ICurrentUserService currentUserService,
    IDateTimeProvider dateTimeProvider,
    IOptions<AcademyOptions> academyOptions,
    ILogger<PaymentRefundService> logger) : IPaymentRefundService
{
    public async Task<Result<RefundPaymentResult>> RefundAsync(
        Guid paymentId,
        string reason,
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
                var now = dateTimeProvider.UtcNowOffset;
                var tz = academyOptions.Value.GetTimeZoneInfo();
                var today = AcademyDate.Today(now, tz);

                var payment = await dbContext.Payments
                    .Include(p => p.Allocations)
                    .FirstOrDefaultAsync(p => p.Id == paymentId, cancellationToken);

                if (payment is null)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return Result.Failure<RefundPaymentResult>(
                        Error.NotFound("Payment.NotFound", $"Payment with ID '{paymentId}' was not found."));
                }

                if (payment.Status != PaymentStatus.Completed)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return Result.Failure<RefundPaymentResult>(
                        Error.Conflict("Payment.AlreadyRefunded", "Payment has already been refunded."));
                }

                if (payment.Method == PaymentMethod.Gateway)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return Result.Failure<RefundPaymentResult>(
                        Error.Validation("Payment.RefundNotSupported", "Gateway payments cannot be refunded via this endpoint."));
                }

                var installments = await dbContext.Installments
                    .Where(i => i.EnrollmentId == payment.EnrollmentId)
                    .OrderBy(i => i.Sequence)
                    .ToListAsync(cancellationToken);

                var installmentById = installments.ToDictionary(i => i.Id);

                foreach (var allocation in payment.Allocations)
                {
                    if (installmentById.TryGetValue(allocation.InstallmentId, out var inst))
                    {
                        var currentState = new InstallmentState(
                            inst.Id,
                            inst.Sequence,
                            inst.DueDate,
                            inst.Amount,
                            inst.PaidAmount,
                            inst.Status);

                        var reversedState = PaymentAllocator.Reverse(currentState, allocation.Amount);

                        inst.PaidAmount = reversedState.PaidAmount;
                        inst.Status = reversedState.Status;
                        inst.UpdatedAt = now;
                    }
                }

                var refundedBy = currentUserService.UserId?.ToString() ?? currentUserService.Email;

                payment.Status = PaymentStatus.Refunded;
                payment.RefundedAt = now;
                payment.RefundedBy = refundedBy;
                payment.RefundReason = reason?.Trim();

                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                logger.LogInformation(
                    "Refunded payment {PaymentId} of amount {Amount} for enrollment {EnrollmentId}. Reason: {Reason}",
                    payment.Id, payment.Amount, payment.EnrollmentId, payment.RefundReason);

                var states = installments
                    .OrderBy(i => i.Sequence)
                    .Select(i => new InstallmentState(i.Id, i.Sequence, i.DueDate, i.Amount, i.PaidAmount, i.Status))
                    .ToList();

                var balance = BalanceCalculator.Calculate(states, today);
                var paymentDto = ToRefundedPaymentDto(payment);

                return Result.Success(new RefundPaymentResult(paymentDto, balance));
            }
            catch (DbUpdateConcurrencyException ex)
            {
                try { await transaction.RollbackAsync(cancellationToken); } catch { }
                logger.LogWarning(ex, "Concurrency conflict while refunding payment {PaymentId}", paymentId);
                return Result.Failure<RefundPaymentResult>(
                    Error.Conflict("Payment.ConcurrencyConflict", "A concurrency conflict occurred while refunding the payment."));
            }
            catch (DbUpdateException ex) when (IsDeadlock(ex))
            {
                try { await transaction.RollbackAsync(cancellationToken); } catch { }
                logger.LogWarning(ex, "Database deadlock while refunding payment {PaymentId}", paymentId);
                return Result.Failure<RefundPaymentResult>(
                    Error.Conflict("Payment.ConcurrencyConflict", "A concurrency conflict occurred while refunding the payment."));
            }
            catch (Exception ex)
            {
                try { await transaction.RollbackAsync(cancellationToken); } catch { }
                logger.LogError(ex, "Failed to refund payment {PaymentId}", paymentId);
                throw;
            }
        });
    }

    private static RefundedPaymentDto ToRefundedPaymentDto(Payment payment)
    {
        var allocations = payment.Allocations
            .Select(a => new RefundPaymentAllocationDto(a.Id, a.InstallmentId, a.Amount))
            .ToList();

        return new RefundedPaymentDto(
            payment.Id,
            payment.EnrollmentId,
            payment.Amount,
            payment.Method,
            payment.Status,
            payment.ReceivedAt,
            payment.ReceivedBy,
            payment.Notes,
            payment.ClientRequestId,
            payment.RefundedAt,
            payment.RefundedBy,
            payment.RefundReason,
            payment.CreatedAt,
            allocations);
    }

    private static bool IsDeadlock(DbUpdateException ex)
    {
        return ex.InnerException is SqlException sqlEx && sqlEx.Number == 1205;
    }
}

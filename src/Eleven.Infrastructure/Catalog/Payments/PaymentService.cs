using System.Data;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Application.Payments.Record;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Domain.Enrollments;
using Eleven.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Catalog.Payments;

public class PaymentService(
    ElevenDbContext dbContext,
    ICurrentUserService currentUserService,
    IDateTimeProvider dateTimeProvider,
    IOptions<AcademyOptions> academyOptions,
    ILogger<PaymentService> logger) : IPaymentService
{
    public async Task<Result<RecordCashPaymentResult>> RecordCashPaymentAsync(
        Guid enrollmentId,
        RecordPaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        var clientRequestId = string.IsNullOrWhiteSpace(request.ClientRequestId)
            ? null
            : request.ClientRequestId.Trim();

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

                var enrollment = await dbContext.Enrollments
                    .Include(e => e.Installments)
                    .FirstOrDefaultAsync(e => e.Id == enrollmentId, cancellationToken);

                if (enrollment is null)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return Result.Failure<RecordCashPaymentResult>(
                        Error.NotFound("Enrollment.NotFound", $"Enrollment with ID '{enrollmentId}' was not found."));
                }

                if (clientRequestId is not null)
                {
                    var existingPayment = await dbContext.Payments
                        .AsNoTracking()
                        .Include(p => p.Allocations)
                        .FirstOrDefaultAsync(
                            p => p.EnrollmentId == enrollmentId && p.ClientRequestId == clientRequestId,
                            cancellationToken);

                    if (existingPayment is not null)
                    {
                        if (!Matches(existingPayment, request)) return Error.Conflict("Admission.Idempotency", "");
                        await transaction.CommitAsync(cancellationToken);
                        var existingBalance = CalculateBalance(enrollment.Installments, today);
                        return Result.Success(new RecordCashPaymentResult(
                            ToPaymentDto(existingPayment),
                            existingBalance,
                            IsCreated: false));
                    }
                }

                if (enrollment.Status == EnrollmentStatus.Cancelled)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return Result.Failure<RecordCashPaymentResult>(
                        Error.Validation("Payment.EnrollmentCancelled", "Cannot record a payment for a cancelled enrollment."));
                }

                var recorded = Record(dbContext, enrollment, request, now, currentUserService.UserId?.ToString(), clientRequestId);
                if (recorded.IsFailure) return recorded.Error;
                var payment = recorded.Value;
                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                logger.LogInformation(
                    "Recorded cash payment {PaymentId} of {Amount} for enrollment {EnrollmentId}",
                    payment.Id, payment.Amount, enrollment.Id);

                var balance = CalculateBalance(enrollment.Installments, today);
                return Result.Success(new RecordCashPaymentResult(
                    ToPaymentDto(payment),
                    balance,
                    IsCreated: true));
            }
            catch (DbUpdateConcurrencyException ex)
            {
                try { await transaction.RollbackAsync(cancellationToken); } catch { }
                logger.LogWarning(ex, "Concurrency conflict while recording payment for enrollment {EnrollmentId}", enrollmentId);
                return Result.Failure<RecordCashPaymentResult>(
                    Error.Conflict("Payment.ConcurrencyConflict", "A concurrency conflict occurred while recording the payment."));
            }
            catch (DbUpdateException ex)
            {
                try { await transaction.RollbackAsync(cancellationToken); } catch { }

                if (clientRequestId is not null && IsClientRequestIdDuplicate(ex))
                {
                    dbContext.ChangeTracker.Clear();
                    var existingPayment = await dbContext.Payments
                        .AsNoTracking()
                        .Include(p => p.Allocations)
                        .FirstOrDefaultAsync(
                            p => p.EnrollmentId == enrollmentId && p.ClientRequestId == clientRequestId,
                            cancellationToken);

                    if (existingPayment is not null)
                    {
                        if (!Matches(existingPayment, request)) return Error.Conflict("Admission.Idempotency", "");
                        var now = dateTimeProvider.UtcNowOffset;
                        var today = AcademyDate.Today(now, academyOptions.Value.GetTimeZoneInfo());
                        var installments = await dbContext.Installments
                            .AsNoTracking()
                            .Where(i => i.EnrollmentId == enrollmentId)
                            .ToListAsync(cancellationToken);

                        return Result.Success(new RecordCashPaymentResult(
                            ToPaymentDto(existingPayment),
                            CalculateBalance(installments, today),
                            IsCreated: false));
                    }
                }

                if (IsDeadlock(ex))
                {
                    logger.LogWarning(ex, "Database deadlock while recording payment for enrollment {EnrollmentId}", enrollmentId);
                    return Result.Failure<RecordCashPaymentResult>(
                        Error.Conflict("Payment.ConcurrencyConflict", "A concurrency conflict occurred while recording the payment."));
                }

                logger.LogError(ex, "Failed to persist cash payment for enrollment {EnrollmentId}", enrollmentId);
                throw;
            }
            catch (Exception ex)
            {
                try { await transaction.RollbackAsync(cancellationToken); } catch { }
                logger.LogError(ex, "Failed to record cash payment for enrollment {EnrollmentId}", enrollmentId);
                throw;
            }
        });
    }

    private static bool Matches(Payment payment, RecordPaymentRequest request) =>
        payment.Amount == request.Amount && payment.Notes == request.Notes &&
        (!request.ReceivedAt.HasValue || request.ReceivedAt == payment.ReceivedAt) &&
        (!request.TargetInstallmentId.HasValue || payment.Allocations.Any(x => x.InstallmentId == request.TargetInstallmentId));

    internal static Result<Payment> Record(ElevenDbContext dbContext, Enrollment enrollment,
        RecordPaymentRequest request, DateTimeOffset now, string? receivedBy, string? clientRequestId)
    {
        var orderedInstallments = enrollment.Installments
            .OrderBy(i => i.Sequence)
            .ToList();
        var states = orderedInstallments
            .Select(i => new InstallmentState(i.Id, i.Sequence, i.DueDate, i.Amount, i.PaidAmount, i.Status))
            .ToList();
        var allocationResult = PaymentAllocator.Allocate(
            request.Amount,
            states,
            request.TargetInstallmentId);
        if (allocationResult.IsFailure)
        {
            return allocationResult.Error;
        }
        var payment = new Payment
        {
            Id = Guid.NewGuid(),
            EnrollmentId = enrollment.Id,
            Amount = decimal.Round(request.Amount, 2, MidpointRounding.AwayFromZero),
            Method = PaymentMethod.Cash,
            Status = PaymentStatus.Completed,
            ReceivedAt = request.ReceivedAt ?? now,
            ReceivedBy = receivedBy,
            Notes = request.Notes,
            ClientRequestId = clientRequestId,
            GatewayName = null,
            GatewayTransactionId = null,
            GatewayStatus = null,
            CreatedAt = now
        };
        var installmentById = orderedInstallments.ToDictionary(i => i.Id);
        var stateById = states.ToDictionary(s => s.Id);
        var allocations = new List<PaymentAllocation>(allocationResult.Value.Count);
        foreach (var line in allocationResult.Value)
        {
            var inst = installmentById[line.InstallmentId];
            var currentState = stateById[line.InstallmentId];
            var updatedState = PaymentAllocator.Apply(currentState, line.Amount);
            inst.PaidAmount = updatedState.PaidAmount;
            inst.Status = updatedState.Status;
            inst.UpdatedAt = now;
            stateById[line.InstallmentId] = updatedState;
            var allocation = new PaymentAllocation
            {
                Id = Guid.NewGuid(),
                PaymentId = payment.Id,
                InstallmentId = inst.Id,
                Amount = line.Amount
            };
            allocations.Add(allocation);
            dbContext.PaymentAllocations.Add(allocation);
        }
        payment.Allocations = allocations;
        dbContext.Payments.Add(payment);
        return payment;
    }

    private static EnrollmentBalance CalculateBalance(IEnumerable<Installment> installments, DateOnly today)
    {
        var states = installments
            .OrderBy(i => i.Sequence)
            .Select(i => new InstallmentState(i.Id, i.Sequence, i.DueDate, i.Amount, i.PaidAmount, i.Status))
            .ToList();

        return BalanceCalculator.Calculate(states, today);
    }

    private static PaymentDto ToPaymentDto(Payment payment)
    {
        var allocations = payment.Allocations
            .Select(a => new PaymentAllocationDto(a.Id, a.InstallmentId, a.Amount))
            .ToList();

        return new PaymentDto(
            payment.Id,
            payment.EnrollmentId,
            payment.Amount,
            payment.Method,
            payment.Status,
            payment.ReceivedAt,
            payment.ReceivedBy,
            payment.Notes,
            payment.ClientRequestId,
            payment.CreatedAt,
            allocations);
    }

    private static bool IsClientRequestIdDuplicate(DbUpdateException ex)
    {
        return ex.InnerException?.Message.Contains("IX_Payments_EnrollmentId_ClientRequestId", StringComparison.OrdinalIgnoreCase) == true
            || ex.Message.Contains("IX_Payments_EnrollmentId_ClientRequestId", StringComparison.OrdinalIgnoreCase)
            || (ex.InnerException is SqlException sqlEx && (sqlEx.Number == 2601 || sqlEx.Number == 2627));
    }

    private static bool IsDeadlock(DbUpdateException ex)
    {
        return ex.InnerException is SqlException sqlEx && sqlEx.Number == 1205;
    }
}

using Eleven.Domain.Common;

namespace Eleven.Domain.Enrollments;

public static class PaymentAllocator
{
    public static Result<IReadOnlyList<AllocationLine>> Allocate(
        decimal amount,
        IReadOnlyList<InstallmentState> installments,
        Guid? targetInstallmentId)
    {
        if (amount <= 0m || decimal.Round(amount, 2) != amount)
        {
            return Result.Failure<IReadOnlyList<AllocationLine>>(
                Error.Validation("Payment.AmountInvalid", "Payment amount must be greater than zero and have at most two decimal places."));
        }

        installments ??= Array.Empty<InstallmentState>();

        if (targetInstallmentId.HasValue)
        {
            var target = installments.FirstOrDefault(i => i.Id == targetInstallmentId.Value);
            if (target is null)
            {
                return Result.Failure<IReadOnlyList<AllocationLine>>(
                    Error.NotFound("Payment.TargetNotFound", $"Target installment '{targetInstallmentId.Value}' was not found."));
            }

            if (target.Status == InstallmentStatus.Paid || target.Status == InstallmentStatus.Waived)
            {
                return Result.Failure<IReadOnlyList<AllocationLine>>(
                    Error.Validation("Payment.TargetNotPayable", "Target installment is not payable (Paid or Waived)."));
            }

            decimal remaining = target.Amount - target.PaidAmount;
            if (remaining <= 0m)
            {
                return Result.Failure<IReadOnlyList<AllocationLine>>(
                    Error.Validation("Payment.TargetNotPayable", "Target installment has no remaining balance."));
            }

            if (amount > remaining)
            {
                return Result.Failure<IReadOnlyList<AllocationLine>>(
                    Error.Validation("Payment.ExceedsInstallment", "Payment amount exceeds remaining installment balance."));
            }

            return Result.Success<IReadOnlyList<AllocationLine>>(new[] { new AllocationLine(target.Id, amount) });
        }

        var payable = installments
            .Where(i => i.Status != InstallmentStatus.Paid && i.Status != InstallmentStatus.Waived && i.Amount > i.PaidAmount)
            .OrderBy(i => i.DueDate)
            .ThenBy(i => i.Sequence)
            .ToList();

        if (payable.Count == 0)
        {
            return Result.Failure<IReadOnlyList<AllocationLine>>(
                Error.Validation("Payment.NothingToPay", "There are no payable installments."));
        }

        decimal totalRemaining = payable.Sum(i => i.Amount - i.PaidAmount);
        if (amount > totalRemaining)
        {
            return Result.Failure<IReadOnlyList<AllocationLine>>(
                Error.Validation("Payment.ExceedsOutstanding", "Payment amount exceeds total outstanding balance."));
        }

        var allocations = new List<AllocationLine>();
        decimal remainingToAllocate = amount;

        foreach (var inst in payable)
        {
            if (remainingToAllocate <= 0m)
            {
                break;
            }

            decimal instRemaining = inst.Amount - inst.PaidAmount;
            decimal allocated = Math.Min(remainingToAllocate, instRemaining);

            allocations.Add(new AllocationLine(inst.Id, allocated));
            remainingToAllocate -= allocated;
        }

        return Result.Success<IReadOnlyList<AllocationLine>>(allocations);
    }

    public static InstallmentState Apply(InstallmentState state, decimal amount)
    {
        if (state is null)
        {
            throw new ArgumentNullException(nameof(state));
        }

        decimal newPaidAmount = state.PaidAmount + amount;
        InstallmentStatus newStatus;

        if (state.Status == InstallmentStatus.Waived)
        {
            newStatus = InstallmentStatus.Waived;
        }
        else if (newPaidAmount >= state.Amount)
        {
            newStatus = InstallmentStatus.Paid;
        }
        else
        {
            newStatus = InstallmentStatus.Pending;
        }

        return state with { PaidAmount = newPaidAmount, Status = newStatus };
    }

    public static InstallmentState Reverse(InstallmentState state, decimal amount)
    {
        if (state is null)
        {
            throw new ArgumentNullException(nameof(state));
        }

        decimal newPaidAmount = Math.Max(0m, state.PaidAmount - amount);
        InstallmentStatus newStatus;

        if (state.Status == InstallmentStatus.Waived)
        {
            newStatus = InstallmentStatus.Waived;
        }
        else if (newPaidAmount >= state.Amount)
        {
            newStatus = InstallmentStatus.Paid;
        }
        else
        {
            newStatus = InstallmentStatus.Pending;
        }

        return state with { PaidAmount = newPaidAmount, Status = newStatus };
    }
}

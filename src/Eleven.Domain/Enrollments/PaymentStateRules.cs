namespace Eleven.Domain.Enrollments;

public record PaymentState(
    bool IsOverdue,
    decimal OverdueAmount,
    int OverdueCount,
    int OldestOverdueDays,
    bool ExceedsGrace);

public static class PaymentStateRules
{
    public static PaymentState Describe(
        IReadOnlyList<InstallmentState> installments,
        DateOnly today,
        int graceDays)
    {
        if (installments is null || installments.Count == 0)
        {
            return new PaymentState(false, 0m, 0, 0, false);
        }

        decimal overdueAmount = 0m;
        int overdueCount = 0;
        int oldestOverdueDays = 0;

        foreach (var inst in installments)
        {
            if (inst.Status == InstallmentStatus.Waived)
            {
                continue;
            }

            if (inst.Status == InstallmentStatus.Paid || inst.PaidAmount >= inst.Amount)
            {
                continue;
            }

            if (inst.DueDate < today)
            {
                decimal remaining = Math.Max(0m, inst.Amount - inst.PaidAmount);
                overdueAmount += remaining;
                overdueCount++;

                int days = today.DayNumber - inst.DueDate.DayNumber;
                if (days > oldestOverdueDays)
                {
                    oldestOverdueDays = days;
                }
            }
        }

        bool isOverdue = overdueCount > 0;
        bool exceedsGrace = isOverdue && oldestOverdueDays > graceDays;

        return new PaymentState(
            IsOverdue: isOverdue,
            OverdueAmount: overdueAmount,
            OverdueCount: overdueCount,
            OldestOverdueDays: oldestOverdueDays,
            ExceedsGrace: exceedsGrace);
    }
}

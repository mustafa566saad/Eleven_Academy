namespace Eleven.Domain.Enrollments;

public static class BalanceCalculator
{
    public static EnrollmentBalance Calculate(IReadOnlyList<InstallmentState> installments, DateOnly today)
    {
        if (installments is null || installments.Count == 0)
        {
            return new EnrollmentBalance(0m, 0m, 0m, 0m, 0);
        }

        decimal totalAmount = 0m;
        decimal paidAmount = 0m;
        decimal outstanding = 0m;
        decimal overdueAmount = 0m;
        int overdueCount = 0;

        foreach (var inst in installments)
        {
            paidAmount += inst.PaidAmount;

            if (inst.Status == InstallmentStatus.Waived)
            {
                continue;
            }

            totalAmount += inst.Amount;
            decimal remaining = Math.Max(0m, inst.Amount - inst.PaidAmount);
            outstanding += remaining;

            var effectiveStatus = InstallmentRules.EffectiveStatus(inst, today);
            if (effectiveStatus == InstallmentStatus.Overdue)
            {
                overdueAmount += remaining;
                overdueCount++;
            }
        }

        return new EnrollmentBalance(totalAmount, paidAmount, outstanding, overdueAmount, overdueCount);
    }
}

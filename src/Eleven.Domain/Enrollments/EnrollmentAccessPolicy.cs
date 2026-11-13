namespace Eleven.Domain.Enrollments;

public static class EnrollmentAccessPolicy
{
    public static AccessDecision HasAccess(
        EnrollmentStatus status,
        IReadOnlyList<InstallmentState> installments,
        DateOnly today,
        int graceDays)
    {
        if (status != EnrollmentStatus.Active && status != EnrollmentStatus.Completed)
        {
            return AccessDecision.DeniedStatus;
        }

        if (installments is null || installments.Count == 0)
        {
            return AccessDecision.Allowed;
        }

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

            int daysOverdue = today.DayNumber - inst.DueDate.DayNumber;
            if (daysOverdue > graceDays)
            {
                return AccessDecision.DeniedOverdue;
            }
        }

        return AccessDecision.Allowed;
    }
}

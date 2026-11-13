namespace Eleven.Domain.Enrollments;

public static class InstallmentRules
{
    public static InstallmentStatus EffectiveStatus(InstallmentState state, DateOnly today)
    {
        if (state is null)
        {
            throw new ArgumentNullException(nameof(state));
        }

        if (state.Status == InstallmentStatus.Paid || state.Status == InstallmentStatus.Waived)
        {
            return state.Status;
        }

        if (state.PaidAmount >= state.Amount)
        {
            return InstallmentStatus.Paid;
        }

        if (state.DueDate < today)
        {
            return InstallmentStatus.Overdue;
        }

        return InstallmentStatus.Pending;
    }
}

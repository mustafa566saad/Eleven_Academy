using Eleven.Domain.Enrollments;

namespace Eleven.Domain.Notifications;

public sealed record InstallmentReminderCandidate(
    Guid InstallmentId,
    Guid StudentId,
    EnrollmentStatus EnrollmentStatus,
    InstallmentStatus Status,
    decimal Amount,
    decimal PaidAmount,
    DateOnly DueDate);

public static class InstallmentReminderRules
{
    public static bool IsDueSoon(
        InstallmentReminderCandidate candidate,
        DateOnly today,
        int leadDays,
        bool alreadyNotified)
    {
        ArgumentNullException.ThrowIfNull(candidate);

        if (alreadyNotified || leadDays < 1)
        {
            return false;
        }

        if (candidate.EnrollmentStatus is not (EnrollmentStatus.Active or EnrollmentStatus.Suspended))
        {
            return false;
        }

        if (candidate.Status != InstallmentStatus.Pending || candidate.PaidAmount >= candidate.Amount)
        {
            return false;
        }

        var cutoff = today.AddDays(leadDays);
        return candidate.DueDate > today && candidate.DueDate <= cutoff;
    }

    public static bool IsOverdue(
        InstallmentReminderCandidate candidate,
        bool alreadyNotified)
    {
        ArgumentNullException.ThrowIfNull(candidate);

        if (alreadyNotified)
        {
            return false;
        }

        if (candidate.EnrollmentStatus is not (EnrollmentStatus.Active or EnrollmentStatus.Suspended))
        {
            return false;
        }

        return candidate.Status == InstallmentStatus.Overdue && candidate.PaidAmount < candidate.Amount;
    }
}

using Eleven.Domain.Enrollments;
using Eleven.Domain.Notifications;
using FluentAssertions;

namespace Eleven.Domain.Tests.Notifications;

public class InstallmentReminderRulesTests
{
    private static readonly DateOnly Today = new(2026, 6, 10);

    private static InstallmentReminderCandidate Make(
        EnrollmentStatus enrollmentStatus = EnrollmentStatus.Active,
        InstallmentStatus status = InstallmentStatus.Pending,
        decimal amount = 1000m,
        decimal paid = 0m,
        int dueOffsetDays = 2) =>
        new(Guid.NewGuid(), Guid.NewGuid(), enrollmentStatus, status, amount, paid, Today.AddDays(dueOffsetDays));

    [Fact]
    public void IsDueSoon_EnforcesDateWindowAndEligibility()
    {
        // Boundaries: today (false), +1 (true), +3 (true), +4 (false)
        InstallmentReminderRules.IsDueSoon(Make(dueOffsetDays: 0), Today, 3, false).Should().BeFalse();
        InstallmentReminderRules.IsDueSoon(Make(dueOffsetDays: -1), Today, 3, false).Should().BeFalse();
        InstallmentReminderRules.IsDueSoon(Make(dueOffsetDays: 1), Today, 3, false).Should().BeTrue();
        InstallmentReminderRules.IsDueSoon(Make(dueOffsetDays: 3), Today, 3, false).Should().BeTrue();
        InstallmentReminderRules.IsDueSoon(Make(dueOffsetDays: 4), Today, 3, false).Should().BeFalse();

        // Already notified / leadDays < 1 / paid / non-Pending / Cancelled / Completed -> false
        InstallmentReminderRules.IsDueSoon(Make(), Today, 3, alreadyNotified: true).Should().BeFalse();
        InstallmentReminderRules.IsDueSoon(Make(), Today, 0, false).Should().BeFalse();
        InstallmentReminderRules.IsDueSoon(Make(paid: 1000m), Today, 3, false).Should().BeFalse();
        InstallmentReminderRules.IsDueSoon(Make(status: InstallmentStatus.Paid), Today, 3, false).Should().BeFalse();
        InstallmentReminderRules.IsDueSoon(Make(status: InstallmentStatus.Waived), Today, 3, false).Should().BeFalse();
        InstallmentReminderRules.IsDueSoon(Make(status: InstallmentStatus.Overdue), Today, 3, false).Should().BeFalse();
        InstallmentReminderRules.IsDueSoon(Make(enrollmentStatus: EnrollmentStatus.Cancelled), Today, 3, false).Should().BeFalse();
        InstallmentReminderRules.IsDueSoon(Make(enrollmentStatus: EnrollmentStatus.Completed), Today, 3, false).Should().BeFalse();
        InstallmentReminderRules.IsDueSoon(Make(enrollmentStatus: EnrollmentStatus.Suspended), Today, 3, false).Should().BeTrue();
    }

    [Fact]
    public void IsOverdue_EnforcesStatusBalanceEnrollmentAndDeduplication()
    {
        InstallmentReminderRules.IsOverdue(Make(status: InstallmentStatus.Overdue), false).Should().BeTrue();
        InstallmentReminderRules.IsOverdue(Make(enrollmentStatus: EnrollmentStatus.Suspended, status: InstallmentStatus.Overdue), false).Should().BeTrue();

        InstallmentReminderRules.IsOverdue(Make(status: InstallmentStatus.Overdue), alreadyNotified: true).Should().BeFalse();
        InstallmentReminderRules.IsOverdue(Make(status: InstallmentStatus.Pending), false).Should().BeFalse();
        InstallmentReminderRules.IsOverdue(Make(status: InstallmentStatus.Paid, paid: 1000m), false).Should().BeFalse();
        InstallmentReminderRules.IsOverdue(Make(status: InstallmentStatus.Waived), false).Should().BeFalse();
        InstallmentReminderRules.IsOverdue(Make(status: InstallmentStatus.Overdue, paid: 1000m), false).Should().BeFalse();
        InstallmentReminderRules.IsOverdue(Make(enrollmentStatus: EnrollmentStatus.Cancelled, status: InstallmentStatus.Overdue), false).Should().BeFalse();
        InstallmentReminderRules.IsOverdue(Make(enrollmentStatus: EnrollmentStatus.Completed, status: InstallmentStatus.Overdue), false).Should().BeFalse();
    }
}

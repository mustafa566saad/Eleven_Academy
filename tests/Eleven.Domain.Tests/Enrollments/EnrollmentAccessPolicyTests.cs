using Eleven.Domain.Enrollments;
using FluentAssertions;
using Xunit;

namespace Eleven.Domain.Tests.Enrollments;

public class EnrollmentAccessPolicyTests
{
    private readonly DateOnly _today = new(2024, 6, 15);

    [Theory]
    [InlineData(EnrollmentStatus.Active, AccessDecision.Allowed)]
    [InlineData(EnrollmentStatus.Completed, AccessDecision.Allowed)]
    [InlineData(EnrollmentStatus.Suspended, AccessDecision.DeniedStatus)]
    [InlineData(EnrollmentStatus.Cancelled, AccessDecision.DeniedStatus)]
    public void HasAccess_EveryEnrollmentStatus_ChecksInitialStatusGate(EnrollmentStatus status, AccessDecision expected)
    {
        var installments = new[]
        {
            new InstallmentState(Guid.NewGuid(), 1, _today.AddDays(5), 100m, 0m, InstallmentStatus.Pending)
        };

        var decision = EnrollmentAccessPolicy.HasAccess(status, installments, _today, graceDays: 3);

        decision.Should().Be(expected);
    }

    [Fact]
    public void HasAccess_DueToday_DaysOverdueZero_Allowed()
    {
        var installments = new[]
        {
            new InstallmentState(Guid.NewGuid(), 1, _today, 100m, 0m, InstallmentStatus.Pending)
        };

        var decision = EnrollmentAccessPolicy.HasAccess(EnrollmentStatus.Active, installments, _today, graceDays: 0);

        decision.Should().Be(AccessDecision.Allowed);
    }

    [Fact]
    public void HasAccess_DueYesterday_EvaluatedAgainstGraceDays()
    {
        var yesterday = _today.AddDays(-1);
        var installments = new[]
        {
            new InstallmentState(Guid.NewGuid(), 1, yesterday, 100m, 0m, InstallmentStatus.Pending)
        };

        // When graceDays is 0, 1 day overdue > 0 -> DeniedOverdue
        EnrollmentAccessPolicy.HasAccess(EnrollmentStatus.Active, installments, _today, graceDays: 0)
            .Should().Be(AccessDecision.DeniedOverdue);

        // When graceDays is 1, 1 day overdue == 1 -> Allowed
        EnrollmentAccessPolicy.HasAccess(EnrollmentStatus.Active, installments, _today, graceDays: 1)
            .Should().Be(AccessDecision.Allowed);

        // When graceDays is 2, 1 day overdue < 2 -> Allowed
        EnrollmentAccessPolicy.HasAccess(EnrollmentStatus.Active, installments, _today, graceDays: 2)
            .Should().Be(AccessDecision.Allowed);
    }

    [Fact]
    public void HasAccess_DaysOverdueEqualsGraceDays_Allowed_GraceDaysPlusOne_Denied()
    {
        // 5 days overdue
        var dueDate = _today.AddDays(-5);
        var installments = new[]
        {
            new InstallmentState(Guid.NewGuid(), 1, dueDate, 100m, 0m, InstallmentStatus.Pending)
        };

        // daysOverdue (5) == graceDays (5) -> Allowed
        EnrollmentAccessPolicy.HasAccess(EnrollmentStatus.Active, installments, _today, graceDays: 5)
            .Should().Be(AccessDecision.Allowed);

        // daysOverdue (5) > graceDays (4) -> DeniedOverdue
        EnrollmentAccessPolicy.HasAccess(EnrollmentStatus.Active, installments, _today, graceDays: 4)
            .Should().Be(AccessDecision.DeniedOverdue);
    }

    [Fact]
    public void HasAccess_PartiallyPaid_StillCountsAsUnpaid()
    {
        var pastDate = _today.AddDays(-10);
        var installments = new[]
        {
            // Amount 100, Paid 95 (5 outstanding), 10 days overdue
            new InstallmentState(Guid.NewGuid(), 1, pastDate, 100m, 95m, InstallmentStatus.Pending)
        };

        var decision = EnrollmentAccessPolicy.HasAccess(EnrollmentStatus.Active, installments, _today, graceDays: 3);

        decision.Should().Be(AccessDecision.DeniedOverdue);
    }

    [Fact]
    public void HasAccess_WaivedAndFullyPaid_IgnoredEvenIfLongOverdue()
    {
        var longPastDate = _today.AddDays(-60);
        var installments = new[]
        {
            new InstallmentState(Guid.NewGuid(), 1, longPastDate, 100m, 0m, InstallmentStatus.Waived),
            new InstallmentState(Guid.NewGuid(), 2, longPastDate, 100m, 100m, InstallmentStatus.Paid)
        };

        var decision = EnrollmentAccessPolicy.HasAccess(EnrollmentStatus.Active, installments, _today, graceDays: 0);

        decision.Should().Be(AccessDecision.Allowed);
    }

    [Fact]
    public void HasAccess_OldestOverdueDecides()
    {
        var installments = new[]
        {
            // Installment 1: 2 days overdue (within grace period of 3)
            new InstallmentState(Guid.NewGuid(), 1, _today.AddDays(-2), 100m, 0m, InstallmentStatus.Pending),

            // Installment 2: 10 days overdue (exceeds grace period of 3)
            new InstallmentState(Guid.NewGuid(), 2, _today.AddDays(-10), 100m, 0m, InstallmentStatus.Pending)
        };

        var decision = EnrollmentAccessPolicy.HasAccess(EnrollmentStatus.Active, installments, _today, graceDays: 3);

        decision.Should().Be(AccessDecision.DeniedOverdue);
    }

    [Fact]
    public void HasAccess_EmptyInstallments_AllowedForActiveAndCompleted()
    {
        EnrollmentAccessPolicy.HasAccess(EnrollmentStatus.Active, Array.Empty<InstallmentState>(), _today, graceDays: 3)
            .Should().Be(AccessDecision.Allowed);

        EnrollmentAccessPolicy.HasAccess(EnrollmentStatus.Completed, Array.Empty<InstallmentState>(), _today, graceDays: 3)
            .Should().Be(AccessDecision.Allowed);
    }
}

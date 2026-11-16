using Eleven.Domain.Enrollments;
using FluentAssertions;
using Xunit;

namespace Eleven.Domain.Tests.Enrollments;

public class PaymentStateRulesTests
{
    private readonly DateOnly _today = new(2026, 11, 15);
    private const int DefaultGraceDays = 3;

    [Fact]
    public void Describe_EmptyOrNullList_ReturnsNotOverdueAndZeros()
    {
        var emptyRes = PaymentStateRules.Describe(Array.Empty<InstallmentState>(), _today, DefaultGraceDays);
        emptyRes.IsOverdue.Should().BeFalse();
        emptyRes.OverdueAmount.Should().Be(0m);
        emptyRes.OverdueCount.Should().Be(0);
        emptyRes.OldestOverdueDays.Should().Be(0);
        emptyRes.ExceedsGrace.Should().BeFalse();

        var nullRes = PaymentStateRules.Describe(null!, _today, DefaultGraceDays);
        nullRes.IsOverdue.Should().BeFalse();
        nullRes.OverdueAmount.Should().Be(0m);
        nullRes.OverdueCount.Should().Be(0);
        nullRes.OldestOverdueDays.Should().Be(0);
        nullRes.ExceedsGrace.Should().BeFalse();
    }

    [Fact]
    public void Describe_NoneOverdue_AllFutureOrPaid_ReturnsNotOverdue()
    {
        var installments = new[]
        {
            // Fully paid past due date
            new InstallmentState(Guid.NewGuid(), 1, _today.AddDays(-10), 500m, 500m, InstallmentStatus.Paid),
            // Unpaid future due date
            new InstallmentState(Guid.NewGuid(), 2, _today.AddDays(5), 500m, 0m, InstallmentStatus.Pending)
        };

        var state = PaymentStateRules.Describe(installments, _today, DefaultGraceDays);

        state.IsOverdue.Should().BeFalse();
        state.OverdueAmount.Should().Be(0m);
        state.OverdueCount.Should().Be(0);
        state.OldestOverdueDays.Should().Be(0);
        state.ExceedsGrace.Should().BeFalse();
    }

    [Fact]
    public void Describe_DueToday_IsNotOverdue()
    {
        var installments = new[]
        {
            new InstallmentState(Guid.NewGuid(), 1, _today, 500m, 0m, InstallmentStatus.Pending)
        };

        var state = PaymentStateRules.Describe(installments, _today, DefaultGraceDays);

        state.IsOverdue.Should().BeFalse();
        state.OverdueAmount.Should().Be(0m);
        state.OverdueCount.Should().Be(0);
        state.OldestOverdueDays.Should().Be(0);
        state.ExceedsGrace.Should().BeFalse();
    }

    [Fact]
    public void Describe_PartiallyPaidOverdueInstallment_CountsWithRemainingAmount()
    {
        var dueDate = _today.AddDays(-2); // 2 days overdue
        var installments = new[]
        {
            // Total 1000, paid 400 -> remaining 600
            new InstallmentState(Guid.NewGuid(), 1, dueDate, 1000m, 400m, InstallmentStatus.Pending)
        };

        var state = PaymentStateRules.Describe(installments, _today, DefaultGraceDays);

        state.IsOverdue.Should().BeTrue();
        state.OverdueAmount.Should().Be(600m);
        state.OverdueCount.Should().Be(1);
        state.OldestOverdueDays.Should().Be(2);
        state.ExceedsGrace.Should().BeFalse(); // 2 <= 3
    }

    [Fact]
    public void Describe_WaivedInstallment_IsIgnoredEvenIfPastDue()
    {
        var pastDate = _today.AddDays(-10);
        var installments = new[]
        {
            new InstallmentState(Guid.NewGuid(), 1, pastDate, 500m, 0m, InstallmentStatus.Waived)
        };

        var state = PaymentStateRules.Describe(installments, _today, DefaultGraceDays);

        state.IsOverdue.Should().BeFalse();
        state.OverdueAmount.Should().Be(0m);
        state.OverdueCount.Should().Be(0);
        state.OldestOverdueDays.Should().Be(0);
        state.ExceedsGrace.Should().BeFalse();
    }

    [Fact]
    public void Describe_ExceedsGrace_AtExactlyGraceDays_IsFalse()
    {
        const int graceDays = 3;
        var dueDate = _today.AddDays(-graceDays); // exactly 3 days overdue

        var installments = new[]
        {
            new InstallmentState(Guid.NewGuid(), 1, dueDate, 500m, 0m, InstallmentStatus.Pending)
        };

        var state = PaymentStateRules.Describe(installments, _today, graceDays);

        state.IsOverdue.Should().BeTrue();
        state.OldestOverdueDays.Should().Be(3);
        state.ExceedsGrace.Should().BeFalse("OldestOverdueDays == graceDays is not exceeding grace");
    }

    [Fact]
    public void Describe_ExceedsGrace_AtGraceDaysPlusOne_IsTrue()
    {
        const int graceDays = 3;
        var dueDate = _today.AddDays(-(graceDays + 1)); // 4 days overdue

        var installments = new[]
        {
            new InstallmentState(Guid.NewGuid(), 1, dueDate, 500m, 0m, InstallmentStatus.Pending)
        };

        var state = PaymentStateRules.Describe(installments, _today, graceDays);

        state.IsOverdue.Should().BeTrue();
        state.OldestOverdueDays.Should().Be(4);
        state.ExceedsGrace.Should().BeTrue("OldestOverdueDays > graceDays exceeds grace");
    }

    [Fact]
    public void Describe_MultipleOverdueInstallments_OldestOverdueDecides()
    {
        const int graceDays = 3;
        var installments = new[]
        {
            // 2 days overdue (remaining 300)
            new InstallmentState(Guid.NewGuid(), 1, _today.AddDays(-2), 500m, 200m, InstallmentStatus.Pending),
            // 7 days overdue (remaining 500)
            new InstallmentState(Guid.NewGuid(), 2, _today.AddDays(-7), 500m, 0m, InstallmentStatus.Pending),
            // Due today (remaining 500) - not overdue
            new InstallmentState(Guid.NewGuid(), 3, _today, 500m, 0m, InstallmentStatus.Pending),
            // Fully paid past due
            new InstallmentState(Guid.NewGuid(), 4, _today.AddDays(-15), 500m, 500m, InstallmentStatus.Paid)
        };

        var state = PaymentStateRules.Describe(installments, _today, graceDays);

        state.IsOverdue.Should().BeTrue();
        state.OverdueAmount.Should().Be(800m); // 300 + 500
        state.OverdueCount.Should().Be(2);
        state.OldestOverdueDays.Should().Be(7);
        state.ExceedsGrace.Should().BeTrue("7 > 3");
    }
}

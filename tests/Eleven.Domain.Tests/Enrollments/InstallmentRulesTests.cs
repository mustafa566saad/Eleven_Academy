using Eleven.Domain.Enrollments;
using FluentAssertions;
using Xunit;

namespace Eleven.Domain.Tests.Enrollments;

public class InstallmentRulesTests
{
    private readonly DateOnly _today = new(2024, 6, 15);

    [Fact]
    public void EffectiveStatus_NullState_ThrowsArgumentNullException()
    {
        var act = () => InstallmentRules.EffectiveStatus(null!, _today);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void EffectiveStatus_Paid_NeverChangesEvenIfPastDue()
    {
        var pastDate = _today.AddDays(-10);
        var state = new InstallmentState(Guid.NewGuid(), 1, pastDate, 100m, 100m, InstallmentStatus.Paid);

        var status = InstallmentRules.EffectiveStatus(state, _today);

        status.Should().Be(InstallmentStatus.Paid);
    }

    [Fact]
    public void EffectiveStatus_Waived_NeverChangesEvenIfPastDue()
    {
        var pastDate = _today.AddDays(-10);
        var state = new InstallmentState(Guid.NewGuid(), 1, pastDate, 100m, 0m, InstallmentStatus.Waived);

        var status = InstallmentRules.EffectiveStatus(state, _today);

        status.Should().Be(InstallmentStatus.Waived);
    }

    [Fact]
    public void EffectiveStatus_FullyPaidAmount_ReturnsPaidEvenIfStateStatusIsPending()
    {
        var pastDate = _today.AddDays(-5);
        var state = new InstallmentState(Guid.NewGuid(), 1, pastDate, 100m, 100m, InstallmentStatus.Pending);

        var status = InstallmentRules.EffectiveStatus(state, _today);

        status.Should().Be(InstallmentStatus.Paid);
    }

    [Fact]
    public void EffectiveStatus_DueToday_ReturnsPendingNotOverdue()
    {
        var state = new InstallmentState(Guid.NewGuid(), 1, _today, 100m, 0m, InstallmentStatus.Pending);

        var status = InstallmentRules.EffectiveStatus(state, _today);

        status.Should().Be(InstallmentStatus.Pending);
    }

    [Fact]
    public void EffectiveStatus_DueYesterday_ReturnsOverdue()
    {
        var yesterday = _today.AddDays(-1);
        var state = new InstallmentState(Guid.NewGuid(), 1, yesterday, 100m, 0m, InstallmentStatus.Pending);

        var status = InstallmentRules.EffectiveStatus(state, _today);

        status.Should().Be(InstallmentStatus.Overdue);
    }

    [Fact]
    public void EffectiveStatus_DueInFuture_ReturnsPending()
    {
        var tomorrow = _today.AddDays(1);
        var state = new InstallmentState(Guid.NewGuid(), 1, tomorrow, 100m, 0m, InstallmentStatus.Pending);

        var status = InstallmentRules.EffectiveStatus(state, _today);

        status.Should().Be(InstallmentStatus.Pending);
    }
}

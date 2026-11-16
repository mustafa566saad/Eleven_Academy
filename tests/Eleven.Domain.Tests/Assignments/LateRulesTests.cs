using Eleven.Domain.Assignments;
using FluentAssertions;
using Xunit;

namespace Eleven.Domain.Tests.Assignments;

public class LateRulesTests
{
    private readonly DateTimeOffset _dueDate = new(2026, 11, 20, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void IsLate_ExactlyAtDueDate_IsOnTime()
    {
        var submittedAt = _dueDate;
        LateRules.IsLate(_dueDate, submittedAt).Should().BeFalse();
    }

    [Fact]
    public void IsLate_BeforeDueDate_IsOnTime()
    {
        var submittedAt = _dueDate.AddMinutes(-10);
        LateRules.IsLate(_dueDate, submittedAt).Should().BeFalse();
    }

    [Fact]
    public void IsLate_DuePlusOneTick_IsLate()
    {
        var submittedAt = _dueDate.AddTicks(1);
        LateRules.IsLate(_dueDate, submittedAt).Should().BeTrue();
    }

    [Fact]
    public void IsLate_ComparesInUtc_AcrossDifferentOffsets()
    {
        // 18:00 UTC == 20:00 UTC+2
        var dueUtc = new DateTimeOffset(2026, 11, 20, 18, 0, 0, TimeSpan.Zero);
        var submittedAtSameInstantInCairo = new DateTimeOffset(2026, 11, 20, 20, 0, 0, TimeSpan.FromHours(2));
        LateRules.IsLate(dueUtc, submittedAtSameInstantInCairo).Should().BeFalse();

        var submittedOneSecondLaterInCairo = new DateTimeOffset(2026, 11, 20, 20, 0, 1, TimeSpan.FromHours(2));
        LateRules.IsLate(dueUtc, submittedOneSecondLaterInCairo).Should().BeTrue();
    }

    [Fact]
    public void DaysLate_OnTime_ReturnsZero()
    {
        LateRules.DaysLate(_dueDate, _dueDate).Should().Be(0);
        LateRules.DaysLate(_dueDate, _dueDate.AddMinutes(-5)).Should().Be(0);
    }

    [Fact]
    public void DaysLate_DuePlusOneTick_ReturnsOneDay()
    {
        LateRules.DaysLate(_dueDate, _dueDate.AddTicks(1)).Should().Be(1);
    }

    [Fact]
    public void DaysLate_DuePlus24Hours_ReturnsOneDay()
    {
        LateRules.DaysLate(_dueDate, _dueDate.AddHours(24)).Should().Be(1);
    }

    [Fact]
    public void DaysLate_DuePlus24HoursPlusOneTick_ReturnsTwoDays()
    {
        LateRules.DaysLate(_dueDate, _dueDate.AddHours(24).AddTicks(1)).Should().Be(2);
    }

    [Fact]
    public void DaysLate_MultipleDays_ReturnsCeiledDays()
    {
        LateRules.DaysLate(_dueDate, _dueDate.AddHours(48)).Should().Be(2);
        LateRules.DaysLate(_dueDate, _dueDate.AddHours(48).AddTicks(1)).Should().Be(3);
    }

    [Fact]
    public void CanSubmit_Reject_OnlyFailsWhenLate()
    {
        var settings = new LateSettings(LatePolicy.Reject, 0m, 0m);

        // On time -> Success
        var onTimeRes = LateRules.CanSubmit(settings, _dueDate, _dueDate);
        onTimeRes.IsSuccess.Should().BeTrue();

        // Late -> Fails with Submission.DeadlinePassed
        var lateRes = LateRules.CanSubmit(settings, _dueDate, _dueDate.AddSeconds(1));
        lateRes.IsFailure.Should().BeTrue();
        lateRes.Error.Code.Should().Be("Submission.DeadlinePassed");
    }

    [Fact]
    public void CanSubmit_AcceptAndAcceptWithPenalty_AlwaysSucceed()
    {
        var acceptSettings = new LateSettings(LatePolicy.Accept, 0m, 0m);
        LateRules.CanSubmit(acceptSettings, _dueDate, _dueDate.AddDays(5)).IsSuccess.Should().BeTrue();

        var penaltySettings = new LateSettings(LatePolicy.AcceptWithPenalty, 5m, 20m);
        LateRules.CanSubmit(penaltySettings, _dueDate, _dueDate.AddDays(5)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void PenaltyPercent_Accept_ReturnsZeroPenalty()
    {
        var settings = new LateSettings(LatePolicy.Accept, 0m, 0m);
        LateRules.PenaltyPercent(settings, _dueDate, _dueDate.AddDays(5)).Should().Be(0m);
    }

    [Fact]
    public void PenaltyPercent_OnTime_ReturnsZeroPenalty()
    {
        var settings = new LateSettings(LatePolicy.AcceptWithPenalty, 10m, 30m);
        LateRules.PenaltyPercent(settings, _dueDate, _dueDate).Should().Be(0m);
    }

    [Fact]
    public void PenaltyPercent_CappedByMaxPenalty()
    {
        // 5% per day, capped at 12% max
        var settings = new LateSettings(LatePolicy.AcceptWithPenalty, 5m, 12m);

        // 1 day late = 5%
        LateRules.PenaltyPercent(settings, _dueDate, _dueDate.AddHours(2)).Should().Be(5m);

        // 2 days late = 10%
        LateRules.PenaltyPercent(settings, _dueDate, _dueDate.AddHours(25)).Should().Be(10m);

        // 3 days late = 15% raw, but capped at 12%
        LateRules.PenaltyPercent(settings, _dueDate, _dueDate.AddHours(50)).Should().Be(12m);

        // 10 days late = 50% raw, still capped at 12%
        LateRules.PenaltyPercent(settings, _dueDate, _dueDate.AddDays(10)).Should().Be(12m);
    }

    [Fact]
    public void FinalScore_RoundingAwayFromZero_MatchesSpecification()
    {
        // 85.55 with 15% penalty -> 85.55 * 0.85 = 72.7175 -> rounds to 72.72
        LateRules.FinalScore(85.55m, 15m).Should().Be(72.72m);

        // 80 with 20% penalty -> 80 * 0.80 = 64.00
        LateRules.FinalScore(80m, 20m).Should().Be(64.00m);

        // 0 penalty -> unchanged
        LateRules.FinalScore(100m, 0m).Should().Be(100.00m);

        // 100% penalty -> 0
        LateRules.FinalScore(100m, 100m).Should().Be(0m);

        // Penalty > 100% -> clamped to 0
        LateRules.FinalScore(100m, 150m).Should().Be(0m);
    }

    [Theory]
    [InlineData(LatePolicy.AcceptWithPenalty, 5, 20, true)]
    [InlineData(LatePolicy.AcceptWithPenalty, 0, 20, false)]
    [InlineData(LatePolicy.AcceptWithPenalty, -1, 20, false)]
    [InlineData(LatePolicy.AcceptWithPenalty, 100.01, 20, false)]
    [InlineData(LatePolicy.AcceptWithPenalty, 10, 0, false)]
    [InlineData(LatePolicy.AcceptWithPenalty, 10, -5, false)]
    [InlineData(LatePolicy.AcceptWithPenalty, 10, 100.01, false)]
    [InlineData(LatePolicy.AcceptWithPenalty, 100, 100, true)]
    [InlineData(LatePolicy.Accept, 0, 0, true)]
    [InlineData(LatePolicy.Accept, 1, 0, false)]
    [InlineData(LatePolicy.Accept, 0, 5, false)]
    [InlineData(LatePolicy.Reject, 0, 0, true)]
    [InlineData(LatePolicy.Reject, 5, 0, false)]
    [InlineData(LatePolicy.Reject, 0, 10, false)]
    public void LateSettingsValidator_Matrix_ValidatesCorrectly(
        LatePolicy policy,
        double perDay,
        double maxPenalty,
        bool expectedSuccess)
    {
        var settings = new LateSettings(policy, (decimal)perDay, (decimal)maxPenalty);
        var result = LateSettingsValidator.Validate(settings);
        result.IsSuccess.Should().Be(expectedSuccess);
    }
}

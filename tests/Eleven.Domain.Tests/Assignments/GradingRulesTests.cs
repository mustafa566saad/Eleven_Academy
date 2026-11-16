using Eleven.Domain.Assignments;
using FluentAssertions;
using Xunit;

namespace Eleven.Domain.Tests.Assignments;

public class GradingRulesTests
{
    [Theory]
    [InlineData(0, false, "Grading.MaxScoreOutOfRange")]
    [InlineData(-1, false, "Grading.MaxScoreOutOfRange")]
    [InlineData(1000, true, null)]
    [InlineData(1000.01, false, "Grading.MaxScoreOutOfRange")]
    [InlineData(100, true, null)]
    [InlineData(50.55, true, null)]
    [InlineData(50.555, false, "Grading.MaxScorePrecision")]
    public void ValidateMaxScore_Boundaries_ValidatesCorrectly(
        double maxScoreDouble,
        bool expectedSuccess,
        string? expectedErrorCode)
    {
        var maxScore = (decimal)maxScoreDouble;
        var result = GradingRules.ValidateMaxScore(maxScore);

        result.IsSuccess.Should().Be(expectedSuccess);
        if (!expectedSuccess)
        {
            result.Error.Code.Should().Be(expectedErrorCode);
        }
    }

    [Fact]
    public void ValidateScore_Boundaries_ValidatesCorrectly()
    {
        decimal maxScore = 100m;

        // 0 -> Success
        GradingRules.ValidateScore(0m, maxScore).IsSuccess.Should().BeTrue();

        // MaxScore (100) -> Success
        GradingRules.ValidateScore(maxScore, maxScore).IsSuccess.Should().BeTrue();

        // Intermediate valid score -> Success
        GradingRules.ValidateScore(85.55m, maxScore).IsSuccess.Should().BeTrue();

        // -0.01 -> OutOfRange failure
        var underRes = GradingRules.ValidateScore(-0.01m, maxScore);
        underRes.IsFailure.Should().BeTrue();
        underRes.Error.Code.Should().Be("Grading.ScoreOutOfRange");

        // MaxScore + 0.01 (100.01) -> OutOfRange failure
        var overRes = GradingRules.ValidateScore(100.01m, maxScore);
        overRes.IsFailure.Should().BeTrue();
        overRes.Error.Code.Should().Be("Grading.ScoreOutOfRange");

        // 3 decimals (85.555) -> ScorePrecision failure
        var precRes = GradingRules.ValidateScore(85.555m, maxScore);
        precRes.IsFailure.Should().BeTrue();
        precRes.Error.Code.Should().Be("Grading.ScorePrecision");
    }

    [Fact]
    public void ValidateFeedback_LengthBoundaries_ValidatesCorrectly()
    {
        // null or empty is valid
        GradingRules.ValidateFeedback(null).IsSuccess.Should().BeTrue();
        GradingRules.ValidateFeedback(string.Empty).IsSuccess.Should().BeTrue();

        // Exactly 4000 characters is valid
        var exactly4000 = new string('A', 4000);
        GradingRules.ValidateFeedback(exactly4000).IsSuccess.Should().BeTrue();

        // 4001 characters fails
        var tooLong4001 = new string('A', 4001);
        var res4001 = GradingRules.ValidateFeedback(tooLong4001);
        res4001.IsFailure.Should().BeTrue();
        res4001.Error.Code.Should().Be("Grading.FeedbackTooLong");
    }
}

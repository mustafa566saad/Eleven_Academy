using Eleven.Domain.Assignments;
using FluentAssertions;
using Xunit;

namespace Eleven.Domain.Tests.Assignments;

public class SubmissionAttemptRulesTests
{
    [Fact]
    public void CanResubmit_LockedAfterGrading_FailsRegardlessOfAttempts()
    {
        // Even with attempts below max, grading locks resubmissions
        var res = SubmissionAttemptRules.CanResubmit(attemptsSoFar: 1, maxAttempts: 5, latestAttemptGraded: true);
        res.IsFailure.Should().BeTrue();
        res.Error.Code.Should().Be("Submission.Locked");
    }

    [Fact]
    public void CanResubmit_MaxAttemptsMinusOne_Succeeds()
    {
        // attemptsSoFar = 2, maxAttempts = 3 -> Can resubmit (attempt 3)
        var res = SubmissionAttemptRules.CanResubmit(attemptsSoFar: 2, maxAttempts: 3, latestAttemptGraded: false);
        res.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void CanResubmit_MaxAttemptsReached_Fails()
    {
        // attemptsSoFar = 3, maxAttempts = 3 -> Cannot resubmit
        var res = SubmissionAttemptRules.CanResubmit(attemptsSoFar: 3, maxAttempts: 3, latestAttemptGraded: false);
        res.IsFailure.Should().BeTrue();
        res.Error.Code.Should().Be("Submission.MaxAttemptsReached");

        // attemptsSoFar > maxAttempts -> Cannot resubmit
        var overRes = SubmissionAttemptRules.CanResubmit(attemptsSoFar: 4, maxAttempts: 3, latestAttemptGraded: false);
        overRes.IsFailure.Should().BeTrue();
        overRes.Error.Code.Should().Be("Submission.MaxAttemptsReached");
    }

    [Fact]
    public void CanResubmit_NullMaxAttempts_AllowsUnlimitedAttempts()
    {
        var res = SubmissionAttemptRules.CanResubmit(attemptsSoFar: 50, maxAttempts: null, latestAttemptGraded: false);
        res.IsSuccess.Should().BeTrue();
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-1, 1)]
    [InlineData(1, 2)]
    [InlineData(5, 6)]
    public void NextAttemptNumber_ReturnsExpectedNextNumber(int attemptsSoFar, int expectedNext)
    {
        SubmissionAttemptRules.NextAttemptNumber(attemptsSoFar).Should().Be(expectedNext);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(1, true)]
    [InlineData(20, true)]
    [InlineData(10, true)]
    [InlineData(0, false)]
    [InlineData(21, false)]
    [InlineData(-1, false)]
    public void ValidateMaxAttempts_Boundaries_ValidatesCorrectly(int? maxAttempts, bool expectedSuccess)
    {
        var res = SubmissionAttemptRules.ValidateMaxAttempts(maxAttempts);
        res.IsSuccess.Should().Be(expectedSuccess);
        if (!expectedSuccess)
        {
            res.Error.Code.Should().Be("Assignment.InvalidMaxAttempts");
        }
    }
}

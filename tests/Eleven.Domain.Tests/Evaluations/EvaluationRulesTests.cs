using Eleven.Domain.Enrollments;
using Eleven.Domain.Evaluations;
using FluentAssertions;

namespace Eleven.Domain.Tests.Evaluations;

public class EvaluationRulesTests
{
    [Theory]
    [InlineData(EnrollmentStatus.Active, true)]
    [InlineData(EnrollmentStatus.Completed, true)]
    [InlineData(EnrollmentStatus.Suspended, false)]
    [InlineData(EnrollmentStatus.Cancelled, false)]
    public void CanEvaluateEnrollment_AllowsOnlyActiveAndCompleted(EnrollmentStatus status, bool expected)
    {
        EvaluationRules.CanEvaluateEnrollment(status).Should().Be(expected);
    }

    [Fact]
    public void ValidateDate_EnforcesCohortStartAndTodayInclusive()
    {
        var start = new DateOnly(2026, 6, 1);
        var today = new DateOnly(2026, 6, 15);

        EvaluationRules.ValidateDate(start, start, today).IsSuccess.Should().BeTrue();
        EvaluationRules.ValidateDate(today, start, today).IsSuccess.Should().BeTrue();
        EvaluationRules.ValidateDate(new DateOnly(2026, 6, 8), start, today).IsSuccess.Should().BeTrue();

        var before = EvaluationRules.ValidateDate(start.AddDays(-1), start, today);
        before.IsFailure.Should().BeTrue();
        before.Error.Code.Should().Be("Evaluation.DateBeforeCohortStart");

        var future = EvaluationRules.ValidateDate(today.AddDays(1), start, today);
        future.IsFailure.Should().BeTrue();
        future.Error.Code.Should().Be("Evaluation.DateInFuture");
    }

    [Fact]
    public void ValidateComments_AllowsUpTo2000CharsAndRejects2001()
    {
        EvaluationRules.ValidateComments(null).IsSuccess.Should().BeTrue();
        EvaluationRules.ValidateComments(string.Empty).IsSuccess.Should().BeTrue();
        EvaluationRules.ValidateComments(new string('a', 2000)).IsSuccess.Should().BeTrue();

        var tooLong = EvaluationRules.ValidateComments(new string('a', 2001));
        tooLong.IsFailure.Should().BeTrue();
        tooLong.Error.Code.Should().Be("Evaluation.CommentsTooLong");
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    [InlineData(0.01, true)]
    [InlineData(100, true)]
    [InlineData(100.01, false)]
    [InlineData(10.123, false)]
    public void ValidateCriterionMaxScore_EnforcesRangeAndPrecision(decimal maxScore, bool expectedValid)
    {
        EvaluationRules.ValidateCriterionMaxScore(maxScore).IsSuccess.Should().Be(expectedValid);
    }

    [Fact]
    public void ValidateScores_CreateMode_ChecksMissingDuplicatesUnknownInactiveRangePrecisionAndComments()
    {
        var c1 = Guid.NewGuid();
        var c2 = Guid.NewGuid();
        var cInactive = Guid.NewGuid();
        var cUnknown = Guid.NewGuid();

        var criteria = new List<CriterionSpec>
        {
            new(c1, 10m, true),
            new(c2, 20m, true),
            new(cInactive, 15m, false)
        };

        // Valid full active set
        EvaluationRules.ValidateScores(
            criteria,
            [new ScoreInput(c1, 8.5m, "Good"), new ScoreInput(c2, 20m)],
            isUpdate: false)
            .Should().BeEmpty();

        // Missing active criterion
        var missing = EvaluationRules.ValidateScores(
            criteria,
            [new ScoreInput(c1, 5m)],
            isUpdate: false);
        missing.Should().ContainSingle(p => p.Field == "scores");

        // Duplicate criterion
        var duplicate = EvaluationRules.ValidateScores(
            criteria,
            [new ScoreInput(c1, 5m), new ScoreInput(c1, 6m), new ScoreInput(c2, 10m)],
            isUpdate: false);
        duplicate.Should().Contain(p => p.Field == "scores[1].criterionId");

        // Unknown & inactive on create
        var unknownAndInactive = EvaluationRules.ValidateScores(
            criteria,
            [new ScoreInput(c1, 5m), new ScoreInput(c2, 10m), new ScoreInput(cUnknown, 5m), new ScoreInput(cInactive, 5m)],
            isUpdate: false);
        unknownAndInactive.Should().Contain(p => p.Field == "scores[2].criterionId");
        unknownAndInactive.Should().Contain(p => p.Field == "scores[3].criterionId");

        // Negative score, > MaxScore, 3 decimals, comment > 500
        var c3 = Guid.NewGuid();
        var c4 = Guid.NewGuid();
        var extended = new List<CriterionSpec>
        {
            new(c1, 10m, true),
            new(c2, 20m, true),
            new(c3, 30m, true),
            new(c4, 40m, true)
        };
        var invalidValues = EvaluationRules.ValidateScores(
            extended,
            [
                new ScoreInput(c1, -0.01m),
                new ScoreInput(c2, 20.01m),
                new ScoreInput(c3, 5.123m),
                new ScoreInput(c4, 10m, new string('c', 501))
            ],
            isUpdate: false);
        invalidValues.Should().Contain(p => p.Field == "scores[0].score");
        invalidValues.Should().Contain(p => p.Field == "scores[1].score");
        invalidValues.Should().Contain(p => p.Field == "scores[2].score");
        invalidValues.Should().Contain(p => p.Field == "scores[3].comment");
    }

    [Fact]
    public void ValidateScores_UpdateMode_AllowsPreservedInactiveAndRejectsUnscoredInactive()
    {
        var cActive = Guid.NewGuid();
        var cInactivePreserved = Guid.NewGuid();
        var cInactiveNew = Guid.NewGuid();

        var criteria = new List<CriterionSpec>
        {
            new(cActive, 10m, true),
            new(cInactivePreserved, 20m, false),
            new(cInactiveNew, 15m, false)
        };

        var preservedSet = new HashSet<Guid> { cInactivePreserved };

        // Omitting inactive preserved is fine; including inactive preserved is fine
        EvaluationRules.ValidateScores(
            criteria,
            [new ScoreInput(cActive, 9m)],
            isUpdate: true,
            preservedSet)
            .Should().BeEmpty();

        EvaluationRules.ValidateScores(
            criteria,
            [new ScoreInput(cActive, 9m), new ScoreInput(cInactivePreserved, 15m)],
            isUpdate: true,
            preservedSet)
            .Should().BeEmpty();

        // Targeting an inactive criterion NOT previously scored is rejected
        var rejected = EvaluationRules.ValidateScores(
            criteria,
            [new ScoreInput(cActive, 9m), new ScoreInput(cInactiveNew, 10m)],
            isUpdate: true,
            preservedSet);
        rejected.Should().ContainSingle(p => p.Field == "scores[1].criterionId");
    }

    [Fact]
    public void ComputeOverallPercentage_RoundsAwayFromZeroAndHandlesZeroDenominator()
    {
        EvaluationRules.ComputeOverallPercentage([]).Should().BeNull();
        EvaluationRules.ComputeOverallPercentage([(0m, 0m)]).Should().BeNull();

        // 2 / 3 * 100 = 66.6666... -> 66.67
        EvaluationRules.ComputeOverallPercentage([(2m, 3m)]).Should().Be(66.67m);

        // 1.005 / 2.000 * 100 = 50.25 -> exact; test AwayFromZero midpoint: 1 / 8 * 100 = 12.5 -> test 1/2000 * 100 = 0.05; 1.005% = 0.201/20 -> 0.015 * 100? Wait: (0.0125 / 100) * 100 = 0.0125; 10.005% = 2.001 / 20 -> 10.005 -> 10.01 (AwayFromZero)
        EvaluationRules.ComputeOverallPercentage([(2.001m, 20m)]).Should().Be(10.01m);
    }

    [Fact]
    public void ApplyVisibility_TracksFirstPublishAndPreservesPublishedAt()
    {
        var t1 = new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);
        var t2 = t1.AddDays(1);
        var t3 = t1.AddDays(2);

        // Draft -> Draft
        var draftToDraft = EvaluationRules.ApplyVisibility(false, null, false, t1);
        draftToDraft.Should().Be(new VisibilityTransitionResult(false, null, false));

        // Draft -> Publish (first time)
        var draftToPublish = EvaluationRules.ApplyVisibility(false, null, true, t1);
        draftToPublish.Should().Be(new VisibilityTransitionResult(true, t1, true));

        // Publish -> Hide (keeps PublishedAt)
        var publishToHide = EvaluationRules.ApplyVisibility(true, t1, false, t2);
        publishToHide.Should().Be(new VisibilityTransitionResult(false, t1, false));

        // Hide -> Republish (keeps original PublishedAt, JustPublished = false)
        var hideToRepublish = EvaluationRules.ApplyVisibility(false, t1, true, t3);
        hideToRepublish.Should().Be(new VisibilityTransitionResult(true, t1, false));
    }
}

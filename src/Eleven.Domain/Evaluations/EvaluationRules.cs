using Eleven.Domain.Common;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Pricing;

namespace Eleven.Domain.Evaluations;

public static class EvaluationRules
{
    public const int MaxCommentsLength = 2000;
    public const int MaxScoreCommentLength = 500;
    public const decimal MaxCriterionScore = 100m;

    public static bool CanEvaluateEnrollment(EnrollmentStatus status) =>
        status is EnrollmentStatus.Active or EnrollmentStatus.Completed;

    public static Result ValidateDate(DateOnly evaluationDate, DateOnly cohortStartDate, DateOnly today)
    {
        if (evaluationDate > today)
        {
            return Result.Failure(Error.Validation(
                "Evaluation.DateInFuture",
                "Evaluation date cannot be in the future."));
        }

        if (evaluationDate < cohortStartDate)
        {
            return Result.Failure(Error.Validation(
                "Evaluation.DateBeforeCohortStart",
                "Evaluation date cannot be before the cohort start date."));
        }

        return Result.Success();
    }

    public static Result ValidateComments(string? comments)
    {
        if (comments is not null && comments.Length > MaxCommentsLength)
        {
            return Result.Failure(Error.Validation(
                "Evaluation.CommentsTooLong",
                $"Evaluation comments cannot exceed {MaxCommentsLength} characters."));
        }

        return Result.Success();
    }

    public static Result ValidateCriterionMaxScore(decimal maxScore)
    {
        if (maxScore <= 0m || maxScore > MaxCriterionScore)
        {
            return Result.Failure(Error.Validation(
                "Criterion.MaxScoreOutOfRange",
                $"Criterion MaxScore must be greater than 0 and at most {MaxCriterionScore}."));
        }

        if (MoneyMath.Round2(maxScore) != maxScore)
        {
            return Result.Failure(Error.Validation(
                "Criterion.MaxScorePrecision",
                "Criterion MaxScore cannot have more than 2 decimal places."));
        }

        return Result.Success();
    }

    public static IReadOnlyList<ScoreValidationProblem> ValidateScores(
        IReadOnlyList<CriterionSpec> criteria,
        IReadOnlyList<ScoreInput> submitted,
        bool isUpdate,
        IReadOnlySet<Guid>? existingInactiveScoredIds = null)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        ArgumentNullException.ThrowIfNull(submitted);

        var problems = new List<ScoreValidationProblem>();
        var criteriaMap = criteria.ToDictionary(c => c.CriterionId);
        var seen = new HashSet<Guid>();

        for (var i = 0; i < submitted.Count; i++)
        {
            var entry = submitted[i];

            if (!seen.Add(entry.CriterionId))
            {
                problems.Add(new ScoreValidationProblem(
                    $"scores[{i}].criterionId",
                    $"Duplicate criterion ID '{entry.CriterionId}'."));
                continue;
            }

            if (!criteriaMap.TryGetValue(entry.CriterionId, out var spec))
            {
                problems.Add(new ScoreValidationProblem(
                    $"scores[{i}].criterionId",
                    $"Unknown criterion ID '{entry.CriterionId}'."));
                continue;
            }

            if (!spec.IsActive)
            {
                var allowedInactive = isUpdate &&
                                      existingInactiveScoredIds is not null &&
                                      existingInactiveScoredIds.Contains(entry.CriterionId);
                if (!allowedInactive)
                {
                    problems.Add(new ScoreValidationProblem(
                        $"scores[{i}].criterionId",
                        $"Criterion '{entry.CriterionId}' is inactive."));
                    continue;
                }
            }

            if (entry.Score < 0m || entry.Score > spec.MaxScore)
            {
                problems.Add(new ScoreValidationProblem(
                    $"scores[{i}].score",
                    $"Score must be between 0 and {spec.MaxScore}."));
            }
            else if (MoneyMath.Round2(entry.Score) != entry.Score)
            {
                problems.Add(new ScoreValidationProblem(
                    $"scores[{i}].score",
                    "Score cannot have more than 2 decimal places."));
            }

            if (entry.Comment is not null && entry.Comment.Length > MaxScoreCommentLength)
            {
                problems.Add(new ScoreValidationProblem(
                    $"scores[{i}].comment",
                    $"Score comment cannot exceed {MaxScoreCommentLength} characters."));
            }
        }

        var missingActive = criteria
            .Where(c => c.IsActive && !seen.Contains(c.CriterionId))
            .Select(c => c.CriterionId)
            .ToList();

        if (missingActive.Count > 0)
        {
            problems.Add(new ScoreValidationProblem(
                "scores",
                $"All active criteria must be scored. Missing: {string.Join(", ", missingActive)}."));
        }

        return problems;
    }

    public static decimal? ComputeOverallPercentage(IReadOnlyList<(decimal Score, decimal MaxScore)> scoredItems)
    {
        ArgumentNullException.ThrowIfNull(scoredItems);

        decimal sumScore = 0m;
        decimal sumMax = 0m;

        foreach (var (score, maxScore) in scoredItems)
        {
            sumScore += score;
            sumMax += maxScore;
        }

        if (sumMax <= 0m)
        {
            return null;
        }

        return MoneyMath.Round2((sumScore / sumMax) * 100m);
    }

    public static VisibilityTransitionResult ApplyVisibility(
        bool currentIsVisible,
        DateTimeOffset? currentPublishedAt,
        bool requestedIsVisible,
        DateTimeOffset utcNow)
    {
        if (requestedIsVisible && currentPublishedAt is null)
        {
            return new VisibilityTransitionResult(true, utcNow, true);
        }

        return new VisibilityTransitionResult(requestedIsVisible, currentPublishedAt, false);
    }
}

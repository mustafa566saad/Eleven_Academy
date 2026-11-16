using Eleven.Domain.Common;

namespace Eleven.Domain.Assignments;

public static class GradingRules
{
    public static Result ValidateMaxScore(decimal maxScore)
    {
        if (maxScore <= 0 || maxScore > 1000m)
        {
            return Result.Failure(Error.Validation(
                "Grading.MaxScoreOutOfRange",
                "MaxScore must be greater than 0 and less than or equal to 1000."));
        }

        if (decimal.Round(maxScore, 2) != maxScore)
        {
            return Result.Failure(Error.Validation(
                "Grading.MaxScorePrecision",
                "MaxScore cannot have more than 2 decimal places."));
        }

        return Result.Success();
    }

    public static Result ValidateScore(decimal score, decimal maxScore)
    {
        if (score < 0 || score > maxScore)
        {
            return Result.Failure(Error.Validation(
                "Grading.ScoreOutOfRange",
                $"Score must be between 0 and {maxScore}."));
        }

        if (decimal.Round(score, 2) != score)
        {
            return Result.Failure(Error.Validation(
                "Grading.ScorePrecision",
                "Score cannot have more than 2 decimal places."));
        }

        return Result.Success();
    }

    public static Result ValidateFeedback(string? feedback)
    {
        if (feedback is not null && feedback.Length > 4000)
        {
            return Result.Failure(Error.Validation(
                "Grading.FeedbackTooLong",
                "Feedback cannot exceed 4000 characters."));
        }

        return Result.Success();
    }
}

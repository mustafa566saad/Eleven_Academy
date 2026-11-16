using Eleven.Domain.Common;

namespace Eleven.Domain.Assignments;

public static class SubmissionAttemptRules
{
    public static Result CanResubmit(int attemptsSoFar, int? maxAttempts, bool latestAttemptGraded)
    {
        if (latestAttemptGraded)
        {
            return Result.Failure(Error.Conflict(
                "Submission.Locked",
                "Cannot resubmit because the latest attempt has already been graded."));
        }

        if (maxAttempts.HasValue && attemptsSoFar >= maxAttempts.Value)
        {
            return Result.Failure(Error.Conflict(
                "Submission.MaxAttemptsReached",
                $"Maximum submission attempts ({maxAttempts.Value}) reached."));
        }

        return Result.Success();
    }

    public static int NextAttemptNumber(int attemptsSoFar)
    {
        return attemptsSoFar <= 0 ? 1 : attemptsSoFar + 1;
    }

    public static Result ValidateMaxAttempts(int? maxAttempts)
    {
        if (!maxAttempts.HasValue)
        {
            return Result.Success();
        }

        if (maxAttempts.Value < 1 || maxAttempts.Value > 20)
        {
            return Result.Failure(Error.Validation(
                "Assignment.InvalidMaxAttempts",
                "MaxAttempts must be between 1 and 20, or null for unlimited."));
        }

        return Result.Success();
    }
}

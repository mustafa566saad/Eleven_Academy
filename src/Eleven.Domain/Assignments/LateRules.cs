using Eleven.Domain.Common;
using Eleven.Domain.Pricing;

namespace Eleven.Domain.Assignments;

public static class LateRules
{
    public static bool IsLate(DateTimeOffset dueDate, DateTimeOffset submittedAt)
    {
        return submittedAt.ToUniversalTime() > dueDate.ToUniversalTime();
    }

    public static int DaysLate(DateTimeOffset dueDate, DateTimeOffset submittedAt)
    {
        if (!IsLate(dueDate, submittedAt))
        {
            return 0;
        }

        var elapsed = submittedAt.ToUniversalTime() - dueDate.ToUniversalTime();
        var days = Math.Ceiling((double)elapsed.Ticks / TimeSpan.TicksPerDay);
        return (int)Math.Max(1, days);
    }

    public static Result CanSubmit(LateSettings settings, DateTimeOffset dueDate, DateTimeOffset submittedAt)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (settings.Policy == LatePolicy.Reject && IsLate(dueDate, submittedAt))
        {
            return Result.Failure(Error.Validation(
                "Submission.DeadlinePassed",
                "Assignment deadline has passed and late submissions are rejected."));
        }

        return Result.Success();
    }

    public static decimal PenaltyPercent(LateSettings settings, DateTimeOffset dueDate, DateTimeOffset submittedAt)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (settings.Policy != LatePolicy.AcceptWithPenalty || !IsLate(dueDate, submittedAt))
        {
            return 0m;
        }

        int daysLate = DaysLate(dueDate, submittedAt);
        decimal rawPenalty = settings.PenaltyPercentPerDay * daysLate;
        return Math.Min(rawPenalty, settings.MaxPenaltyPercent);
    }

    public static decimal FinalScore(decimal score, decimal penaltyPercent)
    {
        var raw = score * (1m - penaltyPercent / 100m);
        return MoneyMath.Round2(Math.Max(0m, raw));
    }
}

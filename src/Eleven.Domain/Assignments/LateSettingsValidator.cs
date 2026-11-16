using Eleven.Domain.Common;

namespace Eleven.Domain.Assignments;

public static class LateSettingsValidator
{
    public static Result Validate(LateSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (settings.Policy == LatePolicy.AcceptWithPenalty)
        {
            if (settings.PenaltyPercentPerDay <= 0 || settings.PenaltyPercentPerDay > 100)
            {
                return Result.Failure(Error.Validation(
                    "LateSettings.InvalidPenaltyPercentPerDay",
                    "PenaltyPercentPerDay must be greater than 0 and less than or equal to 100 when Policy is AcceptWithPenalty."));
            }

            if (settings.MaxPenaltyPercent <= 0 || settings.MaxPenaltyPercent > 100)
            {
                return Result.Failure(Error.Validation(
                    "LateSettings.InvalidMaxPenaltyPercent",
                    "MaxPenaltyPercent must be greater than 0 and less than or equal to 100 when Policy is AcceptWithPenalty."));
            }

            return Result.Success();
        }

        if (settings.PenaltyPercentPerDay != 0 || settings.MaxPenaltyPercent != 0)
        {
            return Result.Failure(Error.Validation(
                "LateSettings.PenaltyMustBeZero",
                "PenaltyPercentPerDay and MaxPenaltyPercent must be 0 when LatePolicy is Accept or Reject."));
        }

        return Result.Success();
    }
}

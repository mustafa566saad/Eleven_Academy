using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Notifications;

public sealed class NotificationJobOptionsValidator : IValidateOptions<NotificationJobOptions>
{
    public ValidateOptionsResult Validate(string? name, NotificationJobOptions options)
    {
        if (options.DueSoonLeadDays < 1)
        {
            return ValidateOptionsResult.Fail("Notifications:DueSoonLeadDays must be at least 1.");
        }

        if (options.IntervalHours < 1)
        {
            return ValidateOptionsResult.Fail("Notifications:IntervalHours must be at least 1.");
        }

        return ValidateOptionsResult.Success;
    }
}

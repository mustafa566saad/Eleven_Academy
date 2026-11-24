using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Notifications;

public sealed class SmtpOptionsValidator : IValidateOptions<SmtpOptions>
{
    public ValidateOptionsResult Validate(string? name, SmtpOptions options)
    {
        if (!options.Enabled)
        {
            return ValidateOptionsResult.Success;
        }

        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(options.Host))
        {
            failures.Add("Smtp:Host is required when Smtp:Enabled is true.");
        }

        if (options.Port <= 0)
        {
            failures.Add("Smtp:Port must be greater than 0 when Smtp:Enabled is true.");
        }

        if (string.IsNullOrWhiteSpace(options.FromAddress))
        {
            failures.Add("Smtp:FromAddress is required when Smtp:Enabled is true.");
        }

        return failures.Count > 0
            ? ValidateOptionsResult.Fail(failures)
            : ValidateOptionsResult.Success;
    }
}

using Eleven.Application.Common.Options;
using Eleven.Application.Common.Uploads;
using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Storage;

public class UploadPolicyOptionsValidator : IValidateOptions<UploadPolicyOptions>
{
    public ValidateOptionsResult Validate(string? name, UploadPolicyOptions options)
    {
        if (options is null)
        {
            return ValidateOptionsResult.Fail("Uploads configuration section is required.");
        }

        var failures = new List<string>();

        ValidateCategory(nameof(UploadPolicyOptions.Materials), options.Materials, failures);
        ValidateCategory(nameof(UploadPolicyOptions.AssignmentAttachments), options.AssignmentAttachments, failures);
        ValidateCategory(nameof(UploadPolicyOptions.SubmissionAttachments), options.SubmissionAttachments, failures);

        return failures.Count > 0
            ? ValidateOptionsResult.Fail(failures)
            : ValidateOptionsResult.Success;
    }

    private static void ValidateCategory(string categoryName, UploadCategoryPolicy? policy, List<string> failures)
    {
        if (policy is null)
        {
            failures.Add($"Uploads:{categoryName} configuration is required.");
            return;
        }

        if (policy.MaxBytes <= 0)
        {
            failures.Add($"Uploads:{categoryName}:MaxBytes must be greater than 0.");
        }

        if (policy.MaxFiles < 1)
        {
            failures.Add($"Uploads:{categoryName}:MaxFiles must be at least 1.");
        }

        if (policy.AllowedExtensions is null || policy.AllowedExtensions.Length == 0)
        {
            failures.Add($"Uploads:{categoryName}:AllowedExtensions must contain at least one extension.");
            return;
        }

        foreach (var rawExt in policy.AllowedExtensions)
        {
            if (string.IsNullOrWhiteSpace(rawExt))
            {
                failures.Add($"Uploads:{categoryName}:AllowedExtensions contains an empty entry.");
                continue;
            }

            var normalized = NormalizeExtension(rawExt);
            if (UploadPolicyOptions.ForbiddenExtensions.Contains(normalized))
            {
                failures.Add($"Uploads:{categoryName}:AllowedExtensions cannot contain forbidden extension '{normalized}'.");
            }
        }
    }

    public static string NormalizeExtension(string ext)
    {
        var trimmed = ext.Trim().ToLowerInvariant();
        return trimmed.StartsWith('.') ? trimmed : $".{trimmed}";
    }
}

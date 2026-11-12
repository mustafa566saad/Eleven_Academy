using Eleven.Domain.Common;

namespace Eleven.Application.Recordings;

public static class RecordingRules
{
    public static Result ValidateSource(string? url, string? storageKey, int? durationSeconds)
    {
        var hasUrl = !string.IsNullOrWhiteSpace(url);
        var hasStorageKey = !string.IsNullOrWhiteSpace(storageKey);

        if (!hasUrl && !hasStorageKey)
        {
            return Result.Failure(
                Error.Validation("Recording.SourceRequired", "Either Url or StorageKey must be provided."));
        }

        if (hasUrl && hasStorageKey)
        {
            return Result.Failure(
                Error.Validation("Recording.MultipleSources", "Cannot specify both Url and StorageKey."));
        }

        if (hasUrl)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            {
                return Result.Failure(
                    Error.Validation("Recording.InvalidUrl", "Url must be a valid absolute HTTPS URL."));
            }
        }

        if (hasStorageKey)
        {
            var key = storageKey!.Trim();

            if (key.Contains(".."))
            {
                return Result.Failure(
                    Error.Validation("Recording.InvalidStorageKey", "Path traversal is not allowed in storage keys."));
            }

            if (key.StartsWith('/'))
            {
                return Result.Failure(
                    Error.Validation("Recording.InvalidStorageKey", "Storage key cannot start with a slash."));
            }

            if (key.Contains('\\'))
            {
                return Result.Failure(
                    Error.Validation("Recording.InvalidStorageKey", "Storage key cannot contain backslashes."));
            }

            if (key.StartsWith("public/", StringComparison.OrdinalIgnoreCase))
            {
                return Result.Failure(
                    Error.Validation("Recording.InvalidStorageKey", "Recordings must be private and cannot use a public storage key."));
            }
        }

        if (durationSeconds.HasValue && durationSeconds.Value < 0)
        {
            return Result.Failure(
                Error.Validation("Recording.InvalidDuration", "Duration cannot be negative."));
        }

        return Result.Success();
    }
}

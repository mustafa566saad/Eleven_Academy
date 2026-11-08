using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Constants;

namespace Eleven.Application.Common.Services;

/// <summary>
/// Evaluates authorization for file requests based on built-in conventions and registered IFileAccessRules.
/// </summary>
public class FileAccessService : IFileAccessService
{
    private readonly IEnumerable<IFileAccessRule> _rules;

    public FileAccessService(IEnumerable<IFileAccessRule> rules)
    {
        _rules = rules;
    }

    public async Task<FileAccessDecision> CanAccessAsync(string key, ICurrentUserService user)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return FileAccessDecision.Forbidden;
        }

        // 1. Keys starting with "public/" -> anonymous access allowed
        if (IsPublicKey(key))
        {
            return FileAccessDecision.Allowed;
        }

        // 2. Any other key requires authentication
        if (!user.IsAuthenticated)
        {
            return FileAccessDecision.RequiresAuthentication;
        }

        // 3. User has permission files.read.any or is SuperAdmin
        if (user.HasPermission(Permissions.FilesReadAny) ||
            user.Roles.Contains(Roles.SuperAdmin, StringComparer.OrdinalIgnoreCase))
        {
            return FileAccessDecision.Allowed;
        }

        // 4. Evaluate registered rules
        var matchingRules = _rules.Where(r => r.AppliesTo(key)).ToList();
        if (matchingRules.Count > 0)
        {
            foreach (var rule in matchingRules)
            {
                if (await rule.CanAccessAsync(key, user))
                {
                    return FileAccessDecision.Allowed;
                }
            }
        }

        // 5. No rule matches or allowed -> deny
        return FileAccessDecision.Forbidden;
    }

    /// <summary>
    /// Checks if the key represents a public file (starts with "public/").
    /// Uses Ordinal comparison to ensure case sensitivity (e.g. "PUBLIC/x" is not public).
    /// </summary>
    public static bool IsPublicKey(string key) =>
        key.StartsWith("public/", StringComparison.Ordinal);
}


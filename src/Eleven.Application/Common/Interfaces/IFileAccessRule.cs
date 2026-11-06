namespace Eleven.Application.Common.Interfaces;

/// <summary>
/// Defines an extensible rule to authorize file access for specific keys/folders.
/// </summary>
public interface IFileAccessRule
{
    /// <summary>
    /// Returns true if this rule applies to the given storage key.
    /// </summary>
    bool AppliesTo(string key);

    /// <summary>
    /// Determines whether the specified user can access the file.
    /// </summary>
    Task<bool> CanAccessAsync(string key, ICurrentUserService user);
}


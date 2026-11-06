namespace Eleven.Application.Common.Interfaces;

public enum FileAccessDecision
{
    Allowed,
    RequiresAuthentication, // HTTP 401
    Forbidden               // HTTP 403
}

/// <summary>
/// Service responsible for evaluating file access decisions against registered rules and permissions.
/// </summary>
public interface IFileAccessService
{
    Task<FileAccessDecision> CanAccessAsync(string key, ICurrentUserService user);
}


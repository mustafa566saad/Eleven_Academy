namespace Eleven.Application.Common.Interfaces;

public sealed record LiveSessionCreateRequest(
    Guid SessionId,
    string Title,
    string? Description,
    DateTime StartTimeUtc,
    int DurationMinutes);

public sealed record LiveSessionResult(
    bool Success,
    string Provider,
    string? JoinUrl,
    string? ExternalEventId,
    string? ErrorMessage);

public interface ILiveSessionProvider
{
    string ProviderName { get; }
    Task<LiveSessionResult> CreateSessionAsync(LiveSessionCreateRequest request, CancellationToken cancellationToken = default);
    Task<string?> GetJoinUrlAsync(string externalEventId, string userIdentifier, CancellationToken cancellationToken = default);
}


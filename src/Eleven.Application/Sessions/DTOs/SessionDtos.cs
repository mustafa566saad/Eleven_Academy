using Eleven.Domain.Enums;

namespace Eleven.Application.Sessions.DTOs;

/// <summary>
/// Administrative session data transfer object including sensitive location details (MeetingLink, Room).
/// </summary>
public record AdminSessionDto(
    Guid Id,
    Guid CohortId,
    string Title,
    string? Description,
    SessionType Type,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string? MeetingLink,
    string? Room,
    int DisplayOrder,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

/// <summary>
/// Request payload to create a new session within a cohort.
/// </summary>
public record CreateSessionRequest(
    string Title,
    string? Description,
    SessionType Type,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string? MeetingLink = null,
    string? Room = null,
    int? DisplayOrder = null);

/// <summary>
/// Request payload to update an existing session.
/// </summary>
public record UpdateSessionRequest(
    string Title,
    string? Description,
    SessionType Type,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string? MeetingLink = null,
    string? Room = null,
    int DisplayOrder = 1);

/// <summary>
/// Request payload to reorder sessions within a cohort.
/// </summary>
public record ReorderSessionsRequest(
    IReadOnlyList<Guid> Ids);

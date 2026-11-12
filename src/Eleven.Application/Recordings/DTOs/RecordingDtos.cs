namespace Eleven.Application.Recordings.DTOs;

public record AdminRecordingDto(
    Guid Id,
    Guid SessionId,
    string? Url,
    string? StorageKey,
    int? DurationSeconds,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

public record CreateRecordingRequest(
    string? Url,
    string? StorageKey,
    int? DurationSeconds);

public record UpdateRecordingRequest(
    string? Url,
    string? StorageKey,
    int? DurationSeconds);

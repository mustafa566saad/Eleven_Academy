using Eleven.Domain.Attendance;

namespace Eleven.Application.Attendance.DTOs;

public sealed record SessionRosterItemDto(
    Guid StudentId,
    string StudentName,
    Guid? RecordId,
    AttendanceStatus? Status,
    string? Notes);

public sealed record SessionRosterDto(
    Guid SessionId,
    Guid CohortId,
    bool IsTaken,
    bool CanMark,
    DateTimeOffset? WindowClosesAt,
    IReadOnlyList<SessionRosterItemDto> Items);

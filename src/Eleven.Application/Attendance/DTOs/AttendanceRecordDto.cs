using Eleven.Domain.Attendance;

namespace Eleven.Application.Attendance.DTOs;

public sealed record AttendanceRecordDto(
    Guid Id,
    Guid SessionId,
    Guid StudentId,
    AttendanceStatus Status,
    string? Notes,
    string MarkedBy,
    DateTimeOffset MarkedAt,
    string? UpdatedBy,
    DateTimeOffset? UpdatedAt);

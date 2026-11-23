using Eleven.Domain.Attendance;
using Eleven.Domain.Common;
using Eleven.Domain.Enums;

namespace Eleven.Application.Attendance.DTOs;

public sealed record CohortAttendanceSessionDto(
    Guid Id,
    string Title,
    DateTimeOffset StartsAt,
    SessionType Type);

public sealed record CohortAttendanceCellDto(
    Guid SessionId,
    Guid? RecordId,
    AttendanceStatus? Status,
    string? Notes);

public sealed record CohortAttendanceStudentDto(
    Guid StudentId,
    string StudentName,
    IReadOnlyList<CohortAttendanceCellDto> Cells);

public sealed record CohortAttendanceGridDto(
    Guid CohortId,
    IReadOnlyList<CohortAttendanceSessionDto> Sessions,
    PagedResult<CohortAttendanceStudentDto> Students);

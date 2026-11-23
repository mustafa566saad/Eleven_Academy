using Eleven.Domain.Attendance;

namespace Eleven.Application.Attendance.DTOs;

public sealed record StudentAttendanceItemDto(
    Guid SessionId,
    string SessionTitle,
    DateTimeOffset StartsAt,
    AttendanceStatus Status);

public sealed record StudentAttendanceSummaryBlockDto(
    int Present,
    int Absent,
    int Late,
    int Excused,
    decimal? Percentage);

public sealed record StudentCohortAttendanceDto(
    Guid CohortId,
    IReadOnlyList<StudentAttendanceItemDto> Items,
    StudentAttendanceSummaryBlockDto Summary);

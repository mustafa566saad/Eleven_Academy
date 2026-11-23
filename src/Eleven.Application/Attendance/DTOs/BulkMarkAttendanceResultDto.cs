using Eleven.Domain.Attendance;

namespace Eleven.Application.Attendance.DTOs;

public sealed record BulkMarkAttendanceResultDto(
    Guid SessionId,
    AttendanceCounts Counts,
    int Created,
    int Updated,
    int Unchanged);

using Eleven.Domain.Attendance;

namespace Eleven.Application.Attendance.Mark;

public sealed record BulkAttendanceEntryRequest(
    Guid StudentId,
    AttendanceStatus Status,
    string? Notes = null);

public sealed record BulkMarkAttendanceRequest(
    IReadOnlyList<BulkAttendanceEntryRequest>? Entries);

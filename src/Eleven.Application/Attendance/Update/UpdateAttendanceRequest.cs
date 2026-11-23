using Eleven.Domain.Attendance;

namespace Eleven.Application.Attendance.Update;

public enum UpdateMode
{
    Instructor = 0,
    Admin = 1
}

public sealed record UpdateAttendanceRequest(
    AttendanceStatus? Status = null,
    string? Notes = null);

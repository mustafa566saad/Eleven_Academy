using Eleven.Domain.Common;
using Eleven.Domain.Enums;

namespace Eleven.Domain.Attendance;

public static class AttendanceRules
{
    public const int MaxNotesLength = 500;

    public static bool IsTrackable(SessionType type, DateTimeOffset? startsAt)
    {
        return (type == SessionType.Live || type == SessionType.InPerson) && startsAt.HasValue;
    }

    public static Result CanMark(DateTimeOffset startsAt, DateTimeOffset now)
    {
        if (now.ToUniversalTime() < startsAt.ToUniversalTime())
        {
            return Result.Failure(Error.Conflict(
                "Attendance.SessionNotStarted",
                "Attendance cannot be marked before the session starts."));
        }

        return Result.Success();
    }

    public static Result CanInstructorEdit(
        DateTimeOffset startsAt,
        DateTimeOffset? endsAt,
        DateTimeOffset now,
        int windowDays)
    {
        if (windowDays <= 0)
        {
            return Result.Success();
        }

        var reference = (endsAt ?? startsAt).ToUniversalTime();
        var deadline = reference.AddDays(windowDays);

        if (now.ToUniversalTime() > deadline)
        {
            return Result.Failure(Error.Conflict(
                "Attendance.EditWindowClosed",
                $"The instructor attendance edit window ({windowDays} days) has closed."));
        }

        return Result.Success();
    }

    public static Result ValidateNotes(string? notes)
    {
        if (notes is not null && notes.Length > MaxNotesLength)
        {
            return Result.Failure(Error.Validation(
                "Attendance.NotesTooLong",
                $"Attendance notes cannot exceed {MaxNotesLength} characters."));
        }

        return Result.Success();
    }
}

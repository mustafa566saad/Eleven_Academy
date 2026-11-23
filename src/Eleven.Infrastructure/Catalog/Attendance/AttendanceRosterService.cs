using Eleven.Application.Attendance.DTOs;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Domain.Attendance;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Enrollments;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Catalog.Attendance;

public sealed class AttendanceRosterService(
    ElevenDbContext dbContext,
    IInstructorOwnershipService ownershipService,
    IDateTimeProvider dateTimeProvider,
    ICurrentUserService currentUserService,
    IOptions<AttendanceOptions> attendanceOptions) : IAttendanceRosterService
{
    public async Task<Result<SessionRosterDto>> GetRosterAsync(Guid sessionId, CancellationToken ct = default)
    {
        var session = await dbContext.Sessions
            .AsNoTracking()
            .Where(s => s.Id == sessionId)
            .Select(s => new { s.Id, s.CohortId, s.Type, s.StartsAt, s.EndsAt })
            .FirstOrDefaultAsync(ct);

        if (session is null)
        {
            return Result.Failure<SessionRosterDto>(
                Error.NotFound("Session.NotFound", $"Session '{sessionId}' was not found."));
        }

        if (!AttendanceRules.IsTrackable(session.Type, session.StartsAt))
        {
            return Result.Failure<SessionRosterDto>(
                Error.Conflict(
                    "Attendance.SessionNotTrackable",
                    "Attendance is not tracked for this session type."));
        }

        var authResult = await ownershipService.EnsureCanManageCohortAsync(session.CohortId, ct);
        if (!authResult.IsSuccess)
        {
            return Result.Failure<SessionRosterDto>(authResult.Error);
        }

        var items = await (
            from e in dbContext.Enrollments.AsNoTracking()
            join u in dbContext.Users.AsNoTracking() on e.StudentId equals u.Id
            join r in dbContext.AttendanceRecords.AsNoTracking().Where(ar => ar.SessionId == sessionId)
                on e.StudentId equals r.StudentId into recordGroup
            from r in recordGroup.DefaultIfEmpty()
            where e.CohortId == session.CohortId && e.Status == EnrollmentStatus.Active
            let studentName = (u.FirstName + " " + u.LastName).Trim()
            orderby studentName, e.StudentId
            select new SessionRosterItemDto(
                e.StudentId,
                studentName,
                r != null ? (Guid?)r.Id : null,
                r != null ? (AttendanceStatus?)r.Status : null,
                r != null ? r.Notes : null)
        ).ToListAsync(ct);

        var now = dateTimeProvider.UtcNowOffset;
        var windowDays = attendanceOptions.Value.InstructorEditWindowDays;
        DateTimeOffset? windowClosesAt = windowDays > 0
            ? session.EndsAt.ToUniversalTime().AddDays(windowDays)
            : null;

        var hasStarted = AttendanceRules.CanMark(session.StartsAt, now).IsSuccess;
        var hasOverride = currentUserService.HasPermission(Permissions.AttendanceOverride);
        var withinWindow = hasOverride || AttendanceRules.CanInstructorEdit(
            session.StartsAt,
            session.EndsAt,
            now,
            windowDays).IsSuccess;

        var isTaken = items.Any(i => i.RecordId.HasValue);
        var canMark = hasStarted && withinWindow;

        return Result.Success(new SessionRosterDto(
            session.Id,
            session.CohortId,
            isTaken,
            canMark,
            windowClosesAt,
            items));
    }

    public async Task<IReadOnlyList<Guid>> GetRosterIdsAsync(Guid cohortId, CancellationToken ct = default)
    {
        return await dbContext.Enrollments
            .AsNoTracking()
            .Where(e => e.CohortId == cohortId && e.Status == EnrollmentStatus.Active)
            .Select(e => e.StudentId)
            .Distinct()
            .ToListAsync(ct);
    }
}

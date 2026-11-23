using Eleven.Application.Attendance.DTOs;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Attendance;
using Eleven.Domain.Common;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Enums;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Attendance;

public sealed class AttendanceGridQueryService(ElevenDbContext dbContext) : IAttendanceGridQueryService
{
    public const int MaxSessionsPerGrid = 200;

    private static readonly EnrollmentStatus[] GridEligibleStatuses =
    [
        EnrollmentStatus.Active,
        EnrollmentStatus.Suspended,
        EnrollmentStatus.Completed
    ];

    public async Task<Result<CohortAttendanceGridDto>> GetGridAsync(
        Guid cohortId,
        int page = 1,
        int pageSize = 20,
        DateTimeOffset? from = null,
        DateTimeOffset? to = null,
        CancellationToken ct = default)
    {
        var cohortExists = await dbContext.Cohorts
            .AsNoTracking()
            .AnyAsync(c => c.Id == cohortId, ct);

        if (!cohortExists)
        {
            return Result.Failure<CohortAttendanceGridDto>(
                Error.NotFound("Cohort.NotFound", $"Cohort '{cohortId}' was not found."));
        }

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        // Query 1: trackable, non-deleted sessions in range, ordered by StartsAt
        var sessionsQuery = dbContext.Sessions
            .AsNoTracking()
            .Where(s => s.CohortId == cohortId &&
                        (s.Type == SessionType.Live || s.Type == SessionType.InPerson));

        if (from.HasValue)
        {
            sessionsQuery = sessionsQuery.Where(s => s.StartsAt >= from.Value);
        }

        if (to.HasValue)
        {
            sessionsQuery = sessionsQuery.Where(s => s.StartsAt <= to.Value);
        }

        var sessions = await sessionsQuery
            .OrderBy(s => s.StartsAt)
            .ThenBy(s => s.DisplayOrder)
            .ThenBy(s => s.Id)
            .Take(MaxSessionsPerGrid + 1)
            .Select(s => new CohortAttendanceSessionDto(s.Id, s.Title, s.StartsAt, s.Type))
            .ToListAsync(ct);

        if (sessions.Count > MaxSessionsPerGrid)
        {
            return Result.Failure<CohortAttendanceGridDto>(
                Error.Conflict(
                    "Attendance.TooManySessions",
                    $"More than {MaxSessionsPerGrid} sessions matched the filter. Please narrow the date range using 'from' and 'to'."));
        }

        // Query 2: paged distinct students (Active, Suspended, Completed), ordered by name
        var distinctStudentIds = dbContext.Enrollments
            .AsNoTracking()
            .Where(e => e.CohortId == cohortId && GridEligibleStatuses.Contains(e.Status))
            .Select(e => e.StudentId)
            .Distinct();

        var studentsQuery =
            from sid in distinctStudentIds
            join u in dbContext.Users.AsNoTracking().IgnoreQueryFilters() on sid equals u.Id
            let studentName = (u.FirstName + " " + u.LastName).Trim()
            orderby studentName, sid
            select new
            {
                StudentId = sid,
                StudentName = studentName
            };

        var totalCount = await studentsQuery.CountAsync(ct);
        var studentPage = await studentsQuery
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        // Query 3: attendance records for those students and sessions
        var recordLookup = new Dictionary<(Guid StudentId, Guid SessionId), (Guid Id, AttendanceStatus Status, string? Notes)>();

        if (studentPage.Count > 0 && sessions.Count > 0)
        {
            var studentIds = studentPage.Select(s => s.StudentId).ToList();
            var sessionIds = sessions.Select(s => s.Id).ToList();

            var records = await dbContext.AttendanceRecords
                .AsNoTracking()
                .Where(r => studentIds.Contains(r.StudentId) && sessionIds.Contains(r.SessionId))
                .Select(r => new { r.Id, r.StudentId, r.SessionId, r.Status, r.Notes })
                .ToListAsync(ct);

            foreach (var rec in records)
            {
                recordLookup[(rec.StudentId, rec.SessionId)] = (rec.Id, rec.Status, rec.Notes);
            }
        }

        var studentDtos = studentPage
            .Select(s => new CohortAttendanceStudentDto(
                s.StudentId,
                s.StudentName,
                sessions.Select(sess =>
                    recordLookup.TryGetValue((s.StudentId, sess.Id), out var rec)
                        ? new CohortAttendanceCellDto(sess.Id, rec.Id, rec.Status, rec.Notes)
                        : new CohortAttendanceCellDto(sess.Id, null, null, null))
                    .ToList()))
            .ToList();

        var pagedStudents = new PagedResult<CohortAttendanceStudentDto>(
            studentDtos,
            totalCount,
            page,
            pageSize);

        return Result.Success(new CohortAttendanceGridDto(cohortId, sessions, pagedStudents));
    }
}

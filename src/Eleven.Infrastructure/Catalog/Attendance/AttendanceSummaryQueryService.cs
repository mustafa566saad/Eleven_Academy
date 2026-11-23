using Eleven.Application.Attendance.DTOs;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Attendance;
using Eleven.Domain.Common;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Enums;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Attendance;

public sealed class AttendanceSummaryQueryService(ElevenDbContext dbContext) : IAttendanceSummaryQueryService
{
    private static readonly EnrollmentStatus[] EligibleStatuses =
    [
        EnrollmentStatus.Active,
        EnrollmentStatus.Suspended,
        EnrollmentStatus.Completed
    ];

    public async Task<Result<CohortAttendanceSummaryDto>> GetSummaryAsync(
        Guid cohortId,
        DateTimeOffset? from = null,
        DateTimeOffset? to = null,
        int page = 1,
        int pageSize = 20,
        string? sort = null,
        CancellationToken ct = default)
    {
        var cohortExists = await dbContext.Cohorts
            .AsNoTracking()
            .AnyAsync(c => c.Id == cohortId, ct);

        if (!cohortExists)
        {
            return Result.Failure<CohortAttendanceSummaryDto>(
                Error.NotFound("Cohort.NotFound", $"Cohort '{cohortId}' was not found."));
        }

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        // Query 1: distinct cohort students (Active, Suspended, Completed)
        var distinctStudentIds = dbContext.Enrollments
            .AsNoTracking()
            .Where(e => e.CohortId == cohortId && EligibleStatuses.Contains(e.Status))
            .Select(e => e.StudentId)
            .Distinct();

        var students = await (
            from sid in distinctStudentIds
            join u in dbContext.Users.AsNoTracking().IgnoreQueryFilters() on sid equals u.Id
            select new
            {
                StudentId = sid,
                Name = (u.FirstName + " " + u.LastName).Trim()
            }
        ).ToListAsync(ct);

        // Query 2: single grouped query by (student, status) over non-deleted trackable sessions in range
        var countsByStudent = new Dictionary<Guid, (int Present, int Absent, int Late, int Excused)>();

        if (students.Count > 0)
        {
            var fromDate = from;
            var toDate = to;

            var recordsQuery =
                from r in dbContext.AttendanceRecords.AsNoTracking()
                join s in dbContext.Sessions.AsNoTracking() on r.SessionId equals s.Id
                where s.CohortId == cohortId &&
                      (s.Type == SessionType.Live || s.Type == SessionType.InPerson) &&
                      (!fromDate.HasValue || s.StartsAt >= fromDate.Value) &&
                      (!toDate.HasValue || s.StartsAt <= toDate.Value)
                group r by new { r.StudentId, r.Status } into g
                select new
                {
                    g.Key.StudentId,
                    g.Key.Status,
                    Count = g.Count()
                };

            var grouped = await recordsQuery.ToListAsync(ct);

            foreach (var row in grouped)
            {
                countsByStudent.TryGetValue(row.StudentId, out var c);
                countsByStudent[row.StudentId] = row.Status switch
                {
                    AttendanceStatus.Present => (c.Present + row.Count, c.Absent, c.Late, c.Excused),
                    AttendanceStatus.Absent => (c.Present, c.Absent + row.Count, c.Late, c.Excused),
                    AttendanceStatus.Late => (c.Present, c.Absent, c.Late + row.Count, c.Excused),
                    AttendanceStatus.Excused => (c.Present, c.Absent, c.Late, c.Excused + row.Count),
                    _ => c
                };
            }
        }

        var allStudentSummaries = new List<(AttendanceCounts Counts, StudentAttendanceSummaryDto Dto)>(students.Count);

        foreach (var student in students)
        {
            var raw = countsByStudent.GetValueOrDefault(student.StudentId);
            var counts = new AttendanceCounts(raw.Present, raw.Absent, raw.Late, raw.Excused);
            var summary = AttendanceCalculator.Summarize(counts);

            allStudentSummaries.Add((
                counts,
                new StudentAttendanceSummaryDto(
                    student.StudentId,
                    student.Name,
                    counts.Present,
                    counts.Absent,
                    counts.Late,
                    counts.Excused,
                    counts.Total,
                    summary.Percentage)));
        }

        var cohortCounts = AttendanceCounts.Combine(allStudentSummaries.Select(x => x.Counts));
        var cohortSummary = AttendanceCalculator.Summarize(cohortCounts);

        var sortByPercentage = string.Equals(sort?.Trim(), "percentage", StringComparison.OrdinalIgnoreCase);

        var ordered = sortByPercentage
            ? allStudentSummaries
                .Select(x => x.Dto)
                .OrderBy(s => !s.Percentage.HasValue)
                .ThenBy(s => s.Percentage)
                .ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(s => s.StudentId)
            : allStudentSummaries
                .Select(x => x.Dto)
                .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(s => s.StudentId);

        var pagedItems = ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        var pagedResult = new PagedResult<StudentAttendanceSummaryDto>(
            pagedItems,
            allStudentSummaries.Count,
            page,
            pageSize);

        return Result.Success(new CohortAttendanceSummaryDto(cohortId, cohortSummary, pagedResult));
    }
}

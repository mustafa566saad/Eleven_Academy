using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Application.Reports.DTOs;
using Eleven.Application.Reports.Interfaces;
using Eleven.Domain.Attendance;
using Eleven.Domain.Common;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Enums;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Catalog.Reports;

public sealed class AttendanceReportService(
    ElevenDbContext dbContext,
    IOptions<AcademyOptions> academyOptions,
    ILanguageContext languageContext) : IAttendanceReportService
{
    private static readonly EnrollmentStatus[] EligibleStatuses =
    [
        EnrollmentStatus.Active,
        EnrollmentStatus.Suspended,
        EnrollmentStatus.Completed
    ];

    public async Task<Result<AttendanceReportResponse>> GetAttendanceReportAsync(
        AttendanceReportQuery query,
        CancellationToken cancellationToken = default)
    {
        if (query.From.HasValue && query.To.HasValue && query.From.Value > query.To.Value)
        {
            return Result.Failure<AttendanceReportResponse>(
                Error.Validation("Reports.InvalidDateRange", "'from' must be less than or equal to 'to'."));
        }

        var tz = academyOptions.Value.GetTimeZoneInfo();
        DateTimeOffset? fromUtc = query.From.HasValue ? ToUtcStartOfDay(query.From.Value, tz) : null;
        DateTimeOffset? toUtcExclusive = query.To.HasValue ? ToUtcStartOfDay(query.To.Value.AddDays(1), tz) : null;

        var recordsQuery =
            from r in dbContext.AttendanceRecords.AsNoTracking()
            join s in dbContext.Sessions.AsNoTracking() on r.SessionId equals s.Id
            where (s.Type == SessionType.Live || s.Type == SessionType.InPerson)
                  && (!query.CohortId.HasValue || s.CohortId == query.CohortId.Value)
                  && (!fromUtc.HasValue || s.StartsAt >= fromUtc.Value)
                  && (!toUtcExclusive.HasValue || s.StartsAt < toUtcExclusive.Value)
                  && dbContext.Enrollments.AsNoTracking().Any(e =>
                      e.CohortId == s.CohortId
                      && e.StudentId == r.StudentId
                      && EligibleStatuses.Contains(e.Status))
            group r by new { s.CohortId, r.Status } into g
            select new
            {
                g.Key.CohortId,
                g.Key.Status,
                Count = g.Count()
            };

        var grouped = await recordsQuery.ToListAsync(cancellationToken);

        var cohortIds = grouped.Select(g => g.CohortId).Distinct().ToList();
        if (query.CohortId.HasValue && !cohortIds.Contains(query.CohortId.Value))
        {
            cohortIds.Add(query.CohortId.Value);
        }

        if (cohortIds.Count == 0)
        {
            return Result.Success(new AttendanceReportResponse(
                Overall: new AttendanceMetricsDto(0, 0, 0, 0, null),
                Cohorts: []));
        }

        var lang = languageContext.Language;
        var cohortMeta = await dbContext.Cohorts
            .AsNoTracking()
            .Where(c => cohortIds.Contains(c.Id))
            .Select(c => new
            {
                c.Id,
                c.Code,
                PreferredTitle = c.Course!.Translations
                    .Where(t => t.LanguageCode == lang)
                    .Select(t => t.Title)
                    .FirstOrDefault(),
                FallbackTitle = c.Course!.Translations
                    .Where(t => t.LanguageCode == "ar")
                    .Select(t => t.Title)
                    .FirstOrDefault()
            })
            .ToDictionaryAsync(c => c.Id, cancellationToken);

        var countsByCohort = new Dictionary<Guid, (int Present, int Absent, int Late, int Excused)>();
        foreach (var row in grouped)
        {
            countsByCohort.TryGetValue(row.CohortId, out var c);
            countsByCohort[row.CohortId] = row.Status switch
            {
                AttendanceStatus.Present => (c.Present + row.Count, c.Absent, c.Late, c.Excused),
                AttendanceStatus.Absent => (c.Present, c.Absent + row.Count, c.Late, c.Excused),
                AttendanceStatus.Late => (c.Present, c.Absent, c.Late + row.Count, c.Excused),
                AttendanceStatus.Excused => (c.Present, c.Absent, c.Late, c.Excused + row.Count),
                _ => c
            };
        }

        var allCounts = new List<AttendanceCounts>(cohortMeta.Count);
        var cohortItems = new List<CohortAttendanceReportItemDto>(cohortMeta.Count);

        foreach (var meta in cohortMeta.Values.OrderBy(m => m.Code, StringComparer.OrdinalIgnoreCase))
        {
            var raw = countsByCohort.GetValueOrDefault(meta.Id);
            var counts = new AttendanceCounts(raw.Present, raw.Absent, raw.Late, raw.Excused);
            var summary = AttendanceCalculator.Summarize(counts);
            allCounts.Add(counts);

            cohortItems.Add(new CohortAttendanceReportItemDto(
                CohortId: meta.Id,
                CohortCode: meta.Code,
                CourseTitle: meta.PreferredTitle ?? meta.FallbackTitle ?? string.Empty,
                Present: counts.Present,
                Late: counts.Late,
                Absent: counts.Absent,
                Excused: counts.Excused,
                AttendancePercentage: summary.Percentage));
        }

        var combined = AttendanceCounts.Combine(allCounts);
        var overallSummary = AttendanceCalculator.Summarize(combined);

        return Result.Success(new AttendanceReportResponse(
            Overall: new AttendanceMetricsDto(
                combined.Present,
                combined.Late,
                combined.Absent,
                combined.Excused,
                overallSummary.Percentage),
            Cohorts: cohortItems));
    }

    private static DateTimeOffset ToUtcStartOfDay(DateOnly date, TimeZoneInfo tz)
    {
        var localMidnight = DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified);
        var utc = TimeZoneInfo.ConvertTimeToUtc(localMidnight, tz);
        return new DateTimeOffset(utc, TimeSpan.Zero);
    }
}

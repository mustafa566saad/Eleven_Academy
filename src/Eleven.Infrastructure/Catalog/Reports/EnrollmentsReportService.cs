using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Application.Reports.DTOs;
using Eleven.Application.Reports.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Reports;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Catalog.Reports;

public sealed class EnrollmentsReportService(
    ElevenDbContext dbContext,
    IOptions<AcademyOptions> academyOptions,
    ILanguageContext languageContext) : IEnrollmentsReportService
{
    public async Task<Result<EnrollmentsReportResponse>> GetEnrollmentsReportAsync(
        EnrollmentsReportQuery query,
        CancellationToken cancellationToken = default)
    {
        if (query.From.HasValue && query.To.HasValue && query.From.Value > query.To.Value)
        {
            return Result.Failure<EnrollmentsReportResponse>(
                Error.Validation("Reports.InvalidDateRange", "'from' must be less than or equal to 'to'."));
        }

        var tz = academyOptions.Value.GetTimeZoneInfo();
        DateTimeOffset? fromUtc = query.From.HasValue ? ToUtcStartOfDay(query.From.Value, tz) : null;
        DateTimeOffset? toUtcExclusive = query.To.HasValue ? ToUtcStartOfDay(query.To.Value.AddDays(1), tz) : null;

        var enrollmentsQuery = dbContext.Enrollments.AsNoTracking();

        if (fromUtc.HasValue)
        {
            enrollmentsQuery = enrollmentsQuery.Where(e => e.EnrolledAt >= fromUtc.Value);
        }

        if (toUtcExclusive.HasValue)
        {
            enrollmentsQuery = enrollmentsQuery.Where(e => e.EnrolledAt < toUtcExclusive.Value);
        }

        if (query.CourseId.HasValue)
        {
            enrollmentsQuery = enrollmentsQuery.Where(e => e.Cohort.CourseId == query.CourseId.Value);
        }

        if (query.CohortId.HasValue)
        {
            enrollmentsQuery = enrollmentsQuery.Where(e => e.CohortId == query.CohortId.Value);
        }

        var grouped = await enrollmentsQuery
            .GroupBy(e => new { e.Cohort.CourseId, e.CohortId, e.Status })
            .Select(g => new
            {
                g.Key.CourseId,
                g.Key.CohortId,
                g.Key.Status,
                Count = g.Count()
            })
            .ToListAsync(cancellationToken);

        if (grouped.Count == 0)
        {
            return Result.Success(new EnrollmentsReportResponse(
                TotalEnrollments: 0,
                StatusBreakdown: new EnrollmentStatusCountsDto(0, 0, 0, 0, 0),
                Items: []));
        }

        var cohortIds = grouped.Select(x => x.CohortId).Distinct().ToList();
        var lang = languageContext.Language;

        var cohortMeta = await dbContext.Cohorts
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(c => cohortIds.Contains(c.Id))
            .Select(c => new
            {
                c.Id,
                c.Code,
                c.CourseId,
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

        var overallCounts = EnrollmentReportAggregator.BuildCounts(
            grouped.Select(g => (g.Status, g.Count)).ToList());

        var items = grouped
            .GroupBy(g => g.CohortId)
            .Select(cohortGroup =>
            {
                var counts = EnrollmentReportAggregator.BuildCounts(
                    cohortGroup.Select(x => (x.Status, x.Count)).ToList());
                cohortMeta.TryGetValue(cohortGroup.Key, out var meta);
                var courseId = meta?.CourseId ?? cohortGroup.First().CourseId;
                var courseTitle = meta?.PreferredTitle ?? meta?.FallbackTitle ?? string.Empty;
                var cohortCode = meta?.Code ?? string.Empty;

                return new CohortEnrollmentReportItemDto(
                    CourseId: courseId,
                    CourseTitle: courseTitle,
                    CohortId: cohortGroup.Key,
                    CohortCode: cohortCode,
                    Active: counts.Active,
                    Suspended: counts.Suspended,
                    Completed: counts.Completed,
                    Cancelled: counts.Cancelled,
                    TotalCount: counts.Total);
            })
            .OrderByDescending(i => i.TotalCount)
            .ThenBy(i => i.CohortCode, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return Result.Success(new EnrollmentsReportResponse(
            TotalEnrollments: overallCounts.Total,
            StatusBreakdown: new EnrollmentStatusCountsDto(
                overallCounts.Active,
                overallCounts.Suspended,
                overallCounts.Completed,
                overallCounts.Cancelled,
                overallCounts.Total),
            Items: items));
    }

    private static DateTimeOffset ToUtcStartOfDay(DateOnly date, TimeZoneInfo tz)
    {
        var localMidnight = DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified);
        var utc = TimeZoneInfo.ConvertTimeToUtc(localMidnight, tz);
        return new DateTimeOffset(utc, TimeSpan.Zero);
    }
}

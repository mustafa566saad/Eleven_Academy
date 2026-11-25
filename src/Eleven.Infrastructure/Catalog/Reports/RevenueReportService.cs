using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Application.Reports.DTOs;
using Eleven.Application.Reports.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Pricing;
using Eleven.Domain.Reports;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Catalog.Reports;

public sealed class RevenueReportService(
    ElevenDbContext dbContext,
    IDateTimeProvider dateTimeProvider,
    IOptions<AcademyOptions> academyOptions) : IRevenueReportService
{
    public async Task<Result<RevenueReportResponse>> GetRevenueReportAsync(
        RevenueReportQuery query,
        CancellationToken cancellationToken = default)
    {
        var tz = academyOptions.Value.GetTimeZoneInfo();
        var today = AcademyDate.Today(dateTimeProvider.UtcNowOffset, tz);

        var to = query.To ?? today;
        var from = query.From ?? to.AddMonths(-6);

        if (from > to)
        {
            return Result.Failure<RevenueReportResponse>(
                Error.Validation("Reports.InvalidDateRange", "'from' must be less than or equal to 'to'."));
        }

        var normalizedGroupBy = string.IsNullOrWhiteSpace(query.GroupBy)
            ? "month"
            : query.GroupBy.Trim().ToLowerInvariant();

        RevenueGroupBy groupBy;
        if (normalizedGroupBy == "month")
        {
            groupBy = RevenueGroupBy.Month;
        }
        else if (normalizedGroupBy == "week")
        {
            groupBy = RevenueGroupBy.Week;
        }
        else
        {
            return Result.Failure<RevenueReportResponse>(
                Error.Validation("Reports.InvalidGroupBy", "groupBy must be 'month' or 'week'."));
        }

        var fromUtc = ToUtcStartOfDay(from, tz);
        var toUtcExclusive = ToUtcStartOfDay(to.AddDays(1), tz);

        var rows = await dbContext.Payments
            .AsNoTracking()
            .Where(p => p.Status == PaymentStatus.Completed
                        && !p.Enrollment.IsDeleted
                        && p.ReceivedAt >= fromUtc
                        && p.ReceivedAt < toUtcExclusive)
            .Select(p => new { p.ReceivedAt, p.Amount })
            .ToListAsync(cancellationToken);

        var points = rows
            .Select(r => new RevenuePointInput(AcademyDate.Today(r.ReceivedAt, tz), r.Amount))
            .ToList();

        var summaries = RevenueBucketBuilder.Build(points, groupBy);
        var periods = summaries
            .Select(s => new RevenuePeriodDto(s.PeriodKey, s.PeriodStart, s.PeriodEnd, s.Revenue, s.PaymentCount))
            .ToList();

        var totalRevenue = MoneyMath.Round2(periods.Sum(p => p.Revenue));
        var totalPaymentCount = periods.Sum(p => p.PaymentCount);

        return Result.Success(new RevenueReportResponse(
            TotalRevenue: totalRevenue,
            PaymentCount: totalPaymentCount,
            Currency: "EGP",
            From: from,
            To: to,
            GroupBy: normalizedGroupBy,
            Periods: periods));
    }

    private static DateTimeOffset ToUtcStartOfDay(DateOnly date, TimeZoneInfo tz)
    {
        var localMidnight = DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified);
        var utc = TimeZoneInfo.ConvertTimeToUtc(localMidnight, tz);
        return new DateTimeOffset(utc, TimeSpan.Zero);
    }
}

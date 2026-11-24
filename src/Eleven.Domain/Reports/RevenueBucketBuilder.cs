using System.Globalization;
using Eleven.Domain.Pricing;

namespace Eleven.Domain.Reports;

public static class RevenueBucketBuilder
{
    public static IReadOnlyList<RevenuePeriodSummary> Build(
        IReadOnlyList<RevenuePointInput> points,
        RevenueGroupBy groupBy)
    {
        ArgumentNullException.ThrowIfNull(points);

        if (points.Count == 0)
        {
            return [];
        }

        var buckets = new Dictionary<DateOnly, (DateOnly PeriodEnd, string PeriodKey, decimal Sum, int Count)>();

        foreach (var point in points)
        {
            var (periodStart, periodEnd, periodKey) = GetPeriodBounds(point.LocalDate, groupBy);

            if (buckets.TryGetValue(periodStart, out var current))
            {
                buckets[periodStart] = (current.PeriodEnd, current.PeriodKey, current.Sum + point.Amount, current.Count + 1);
            }
            else
            {
                buckets[periodStart] = (periodEnd, periodKey, point.Amount, 1);
            }
        }

        return buckets
            .OrderBy(kvp => kvp.Key)
            .Select(kvp => new RevenuePeriodSummary(
                kvp.Value.PeriodKey,
                kvp.Key,
                kvp.Value.PeriodEnd,
                MoneyMath.Round2(kvp.Value.Sum),
                kvp.Value.Count))
            .ToList();
    }

    private static (DateOnly PeriodStart, DateOnly PeriodEnd, string PeriodKey) GetPeriodBounds(
        DateOnly date,
        RevenueGroupBy groupBy) =>
        groupBy switch
        {
            RevenueGroupBy.Month => GetMonthBounds(date),
            RevenueGroupBy.Week => GetWeekBounds(date),
            _ => throw new ArgumentOutOfRangeException(nameof(groupBy), groupBy, "Unsupported revenue grouping.")
        };

    private static (DateOnly PeriodStart, DateOnly PeriodEnd, string PeriodKey) GetMonthBounds(DateOnly date)
    {
        var start = new DateOnly(date.Year, date.Month, 1);
        var end = new DateOnly(date.Year, date.Month, DateTime.DaysInMonth(date.Year, date.Month));
        var key = start.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        return (start, end, key);
    }

    private static (DateOnly PeriodStart, DateOnly PeriodEnd, string PeriodKey) GetWeekBounds(DateOnly date)
    {
        var daysSinceMonday = ((int)date.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7;
        var start = date.AddDays(-daysSinceMonday);
        var end = start.AddDays(6);
        var key = start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return (start, end, key);
    }
}

using Eleven.Domain.Reports;
using FluentAssertions;

namespace Eleven.Domain.Tests.Reports;

public class RevenueBucketBuilderTests
{
    [Fact]
    public void Build_EmptyPoints_ReturnsEmptyList()
    {
        var result = RevenueBucketBuilder.Build([], RevenueGroupBy.Month);

        result.Should().BeEmpty();
    }

    [Fact]
    public void Build_ByMonthAcrossYearBoundary_GroupsAndOrdersChronologically()
    {
        var points = new List<RevenuePointInput>
        {
            new(new DateOnly(2026, 1, 15), 250.334m),
            new(new DateOnly(2025, 12, 31), 500.005m),
            new(new DateOnly(2025, 12, 1), 100.10m),
            new(new DateOnly(2026, 1, 2), 149.666m)
        };

        var result = RevenueBucketBuilder.Build(points, RevenueGroupBy.Month);

        result.Should().HaveCount(2);

        result[0].Should().Be(new RevenuePeriodSummary(
            "2025-12",
            new DateOnly(2025, 12, 1),
            new DateOnly(2025, 12, 31),
            600.11m,
            2));

        result[1].Should().Be(new RevenuePeriodSummary(
            "2026-01",
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 1, 31),
            400.00m,
            2));
    }

    [Fact]
    public void Build_ByWeek_UsesMondayStartAndIncludesSundayInPriorMondayWeek()
    {
        // 2026-11-23 is Monday; 2026-11-29 is Sunday of that same week; 2026-11-30 is next Monday.
        var points = new List<RevenuePointInput>
        {
            new(new DateOnly(2026, 11, 30), 300.00m),
            new(new DateOnly(2026, 11, 29), 150.125m),
            new(new DateOnly(2026, 11, 23), 200.125m),
            new(new DateOnly(2026, 11, 25), 49.75m)
        };

        var result = RevenueBucketBuilder.Build(points, RevenueGroupBy.Week);

        result.Should().HaveCount(2);

        result[0].Should().Be(new RevenuePeriodSummary(
            "2026-11-23",
            new DateOnly(2026, 11, 23),
            new DateOnly(2026, 11, 29),
            400.00m,
            3));

        result[1].Should().Be(new RevenuePeriodSummary(
            "2026-11-30",
            new DateOnly(2026, 11, 30),
            new DateOnly(2026, 12, 6),
            300.00m,
            1));
    }
}

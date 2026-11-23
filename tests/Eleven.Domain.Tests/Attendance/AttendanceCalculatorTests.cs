using Eleven.Domain.Attendance;
using FluentAssertions;
using Xunit;

namespace Eleven.Domain.Tests.Attendance;

public class AttendanceCalculatorTests
{
    [Theory]
    [InlineData(3, 1, 1, 2, 80.00)]
    [InlineData(0, 4, 0, 0, 0.00)]
    [InlineData(5, 0, 0, 0, 100.00)]
    [InlineData(2, 1, 0, 0, 66.67)]
    [InlineData(1, 2, 1, 5, 50.00)]
    public void Summarize_WithAttendedOrAbsentRecords_ComputesRoundedPercentageExcludingExcused(
        int present,
        int absent,
        int late,
        int excused,
        decimal expectedPercentage)
    {
        var counts = new AttendanceCounts(present, absent, late, excused);

        var summary = AttendanceCalculator.Summarize(counts);

        summary.Counts.Should().Be(counts);
        summary.Counts.Total.Should().Be(present + absent + late + excused);
        summary.Percentage.Should().Be(expectedPercentage);
    }

    [Fact]
    public void Summarize_AllExcused_ReturnsNullPercentage()
    {
        var summary = AttendanceCalculator.Summarize(new AttendanceCounts(0, 0, 0, 5));

        summary.Counts.Total.Should().Be(5);
        summary.Percentage.Should().BeNull();
    }

    [Fact]
    public void Summarize_AllZero_ReturnsNullPercentage()
    {
        var summary = AttendanceCalculator.Summarize(AttendanceCounts.Empty);

        summary.Counts.Total.Should().Be(0);
        summary.Percentage.Should().BeNull();
    }

    [Fact]
    public void Combine_SumsCountsAcrossMultipleEntries()
    {
        var combined = AttendanceCounts.Combine(
        [
            new AttendanceCounts(3, 1, 0, 2),
            new AttendanceCounts(2, 0, 1, 1),
            new AttendanceCounts(0, 2, 1, 0)
        ]);

        combined.Should().Be(new AttendanceCounts(5, 3, 2, 3));
        combined.Total.Should().Be(13);
    }

    [Fact]
    public void Combine_EmptySequence_ReturnsZeros()
    {
        var combined = AttendanceCounts.Combine([]);

        combined.Should().Be(AttendanceCounts.Empty);
        combined.Total.Should().Be(0);
    }
}

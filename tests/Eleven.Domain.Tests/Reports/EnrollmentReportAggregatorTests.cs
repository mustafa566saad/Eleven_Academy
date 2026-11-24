using Eleven.Domain.Enrollments;
using Eleven.Domain.Reports;
using FluentAssertions;

namespace Eleven.Domain.Tests.Reports;

public class EnrollmentReportAggregatorTests
{
    [Fact]
    public void BuildCounts_EmptyInput_ReturnsAllZeros()
    {
        var result = EnrollmentReportAggregator.BuildCounts([]);

        result.Should().Be(new EnrollmentStatusCounts(0, 0, 0, 0, 0));
    }

    [Fact]
    public void BuildCounts_PartialStatuses_SumsProvidedStatusesAndTotal()
    {
        var rows = new List<(EnrollmentStatus Status, int Count)>
        {
            (EnrollmentStatus.Active, 4),
            (EnrollmentStatus.Active, 2),
            (EnrollmentStatus.Completed, 3)
        };

        var result = EnrollmentReportAggregator.BuildCounts(rows);

        result.Should().Be(new EnrollmentStatusCounts(6, 0, 3, 0, 9));
    }

    [Fact]
    public void BuildCounts_AllFourStatuses_SumsAccurately()
    {
        var rows = new List<(EnrollmentStatus Status, int Count)>
        {
            (EnrollmentStatus.Active, 10),
            (EnrollmentStatus.Suspended, 2),
            (EnrollmentStatus.Completed, 5),
            (EnrollmentStatus.Cancelled, 3)
        };

        var result = EnrollmentReportAggregator.BuildCounts(rows);

        result.Should().Be(new EnrollmentStatusCounts(10, 2, 5, 3, 20));
    }
}

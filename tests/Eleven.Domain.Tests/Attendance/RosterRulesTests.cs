using Eleven.Domain.Attendance;
using FluentAssertions;
using Xunit;

namespace Eleven.Domain.Tests.Attendance;

public class RosterRulesTests
{
    [Fact]
    public void Check_PerfectMatch_ReturnsEmptyMissingUnknownAndDuplicates()
    {
        var s1 = Guid.NewGuid();
        var s2 = Guid.NewGuid();

        var result = RosterRules.Check([s1, s2], [s2, s1]);

        result.Missing.Should().BeEmpty();
        result.Unknown.Should().BeEmpty();
        result.Duplicates.Should().BeEmpty();
    }

    [Fact]
    public void Check_MissingUnknownAndDuplicates_ReportsEachAccurately()
    {
        var s1 = Guid.NewGuid();
        var s2 = Guid.NewGuid();
        var s3 = Guid.NewGuid();
        var outsider1 = Guid.NewGuid();
        var outsider2 = Guid.NewGuid();

        var result = RosterRules.Check(
            roster: [s1, s2, s3],
            submitted: [s1, s1, outsider1, s2, outsider2, outsider1]);

        result.Missing.Should().Equal([s3]);
        result.Unknown.Should().Equal([outsider1, outsider2]);
        result.Duplicates.Should().Equal([s1, outsider1]);
    }

    [Fact]
    public void Check_EmptyRoster_WithEmptySubmitted_ReturnsAllEmpty()
    {
        var result = RosterRules.Check([], []);

        result.Missing.Should().BeEmpty();
        result.Unknown.Should().BeEmpty();
        result.Duplicates.Should().BeEmpty();
    }

    [Fact]
    public void Check_EmptyRoster_WithSubmittedIds_ReportsAllAsUnknown()
    {
        var u1 = Guid.NewGuid();
        var result = RosterRules.Check([], [u1]);

        result.Missing.Should().BeEmpty();
        result.Unknown.Should().Equal([u1]);
        result.Duplicates.Should().BeEmpty();
    }
}

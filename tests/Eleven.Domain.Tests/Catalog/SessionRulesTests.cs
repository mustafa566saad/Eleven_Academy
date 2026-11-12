using Eleven.Domain.Catalog;
using Eleven.Domain.Enums;
using FluentAssertions;
using Xunit;

namespace Eleven.Domain.Tests.Catalog;

public class SessionRulesTests
{
    private readonly DateOnly _cohortStart = new(2026, 1, 1);
    private readonly DateOnly _cohortEnd = new(2026, 3, 31);

    [Fact]
    public void LiveSession_WithValidHttpsUrl_Succeeds()
    {
        var starts = new DateTimeOffset(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);
        var ends = new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);

        var result = SessionRules.ValidateSession(
            SessionType.Live,
            "https://meet.google.com/abc-defg-hij",
            null,
            starts,
            ends,
            _cohortStart,
            _cohortEnd);

        result.IsSuccess.Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("not-a-url")]
    [InlineData("http://insecure.com/meeting")]
    public void LiveSession_WithInvalidMeetingLink_Fails(string? link)
    {
        var starts = new DateTimeOffset(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);
        var ends = new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);

        var result = SessionRules.ValidateSession(
            SessionType.Live,
            link,
            null,
            starts,
            ends,
            _cohortStart,
            _cohortEnd);

        result.IsSuccess.Should().BeFalse();
        result.Error.Code.Should().Be("Session.LiveMeetingLinkRequired");
    }

    [Fact]
    public void InPersonSession_WithValidRoom_Succeeds()
    {
        var starts = new DateTimeOffset(2026, 2, 1, 14, 0, 0, TimeSpan.Zero);
        var ends = new DateTimeOffset(2026, 2, 1, 17, 0, 0, TimeSpan.Zero);

        var result = SessionRules.ValidateSession(
            SessionType.InPerson,
            null,
            "Room 101 - Building A",
            starts,
            ends,
            _cohortStart,
            _cohortEnd);

        result.IsSuccess.Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void InPersonSession_WithoutRoom_Fails(string? room)
    {
        var starts = new DateTimeOffset(2026, 2, 1, 14, 0, 0, TimeSpan.Zero);
        var ends = new DateTimeOffset(2026, 2, 1, 17, 0, 0, TimeSpan.Zero);

        var result = SessionRules.ValidateSession(
            SessionType.InPerson,
            null,
            room,
            starts,
            ends,
            _cohortStart,
            _cohortEnd);

        result.IsSuccess.Should().BeFalse();
        result.Error.Code.Should().Be("Session.InPersonRoomRequired");
    }

    [Fact]
    public void RecordedSession_WithNeitherMeetingLinkNorRoom_Succeeds()
    {
        var starts = new DateTimeOffset(2026, 2, 10, 9, 0, 0, TimeSpan.Zero);
        var ends = new DateTimeOffset(2026, 2, 10, 11, 0, 0, TimeSpan.Zero);

        var result = SessionRules.ValidateSession(
            SessionType.Recorded,
            null,
            null,
            starts,
            ends,
            _cohortStart,
            _cohortEnd);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void RecordedSession_WithMeetingLinkOrRoom_Fails()
    {
        var starts = new DateTimeOffset(2026, 2, 10, 9, 0, 0, TimeSpan.Zero);
        var ends = new DateTimeOffset(2026, 2, 10, 11, 0, 0, TimeSpan.Zero);

        var resultWithLink = SessionRules.ValidateSession(
            SessionType.Recorded,
            "https://meet.google.com/xyz",
            null,
            starts,
            ends,
            _cohortStart,
            _cohortEnd);

        resultWithLink.IsSuccess.Should().BeFalse();
        resultWithLink.Error.Code.Should().Be("Session.RecordedHasNeither");

        var resultWithRoom = SessionRules.ValidateSession(
            SessionType.Recorded,
            null,
            "Lab 2",
            starts,
            ends,
            _cohortStart,
            _cohortEnd);

        resultWithRoom.IsSuccess.Should().BeFalse();
        resultWithRoom.Error.Code.Should().Be("Session.RecordedHasNeither");
    }

    [Fact]
    public void EndsAt_LessOrEqualToStartsAt_Fails()
    {
        var time = new DateTimeOffset(2026, 2, 1, 10, 0, 0, TimeSpan.Zero);

        var resultEqual = SessionRules.ValidateSession(
            SessionType.Live,
            "https://meet.google.com/valid",
            null,
            time,
            time,
            _cohortStart,
            _cohortEnd);

        resultEqual.IsSuccess.Should().BeFalse();
        resultEqual.Error.Code.Should().Be("Session.InvalidTimes");

        var resultLess = SessionRules.ValidateSession(
            SessionType.Live,
            "https://meet.google.com/valid",
            null,
            time,
            time.AddHours(-1),
            _cohortStart,
            _cohortEnd);

        resultLess.IsSuccess.Should().BeFalse();
        resultLess.Error.Code.Should().Be("Session.InvalidTimes");
    }

    [Fact]
    public void OutsideCohortWindow_Fails()
    {
        // Before cohort start
        var earlyStarts = new DateTimeOffset(2025, 12, 31, 10, 0, 0, TimeSpan.Zero);
        var earlyEnds = new DateTimeOffset(2025, 12, 31, 12, 0, 0, TimeSpan.Zero);

        var resultEarly = SessionRules.ValidateSession(
            SessionType.Live,
            "https://meet.google.com/valid",
            null,
            earlyStarts,
            earlyEnds,
            _cohortStart,
            _cohortEnd);

        resultEarly.IsSuccess.Should().BeFalse();
        resultEarly.Error.Code.Should().Be("Session.OutsideCohortWindow");

        // After cohort end
        var lateStarts = new DateTimeOffset(2026, 4, 1, 10, 0, 0, TimeSpan.Zero);
        var lateEnds = new DateTimeOffset(2026, 4, 1, 12, 0, 0, TimeSpan.Zero);

        var resultLate = SessionRules.ValidateSession(
            SessionType.Live,
            "https://meet.google.com/valid",
            null,
            lateStarts,
            lateEnds,
            _cohortStart,
            _cohortEnd);

        resultLate.IsSuccess.Should().BeFalse();
        resultLate.Error.Code.Should().Be("Session.OutsideCohortWindow");
    }

    [Fact]
    public void NextDisplayOrder_CalculatesCorrectly()
    {
        SessionRules.NextDisplayOrder([]).Should().Be(1);
        SessionRules.NextDisplayOrder([1, 2, 3]).Should().Be(4);
        SessionRules.NextDisplayOrder([10, 2, 7]).Should().Be(11);
    }

    [Fact]
    public void ValidateReorder_ExactSet_Succeeds()
    {
        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();
        var id3 = Guid.NewGuid();

        var result = SessionRules.ValidateReorder([id1, id2, id3], [id3, id1, id2]);
        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void ValidateReorder_DuplicateOrMissingOrExtra_Fails()
    {
        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();
        var id3 = Guid.NewGuid();

        // Duplicate
        SessionRules.ValidateReorder([id1, id2, id3], [id1, id1, id2]).IsSuccess.Should().BeFalse();

        // Missing
        SessionRules.ValidateReorder([id1, id2, id3], [id1, id2]).IsSuccess.Should().BeFalse();

        // Extra
        SessionRules.ValidateReorder([id1, id2], [id1, id2, id3]).IsSuccess.Should().BeFalse();
    }
}

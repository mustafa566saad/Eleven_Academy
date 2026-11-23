using Eleven.Domain.Attendance;
using Eleven.Domain.Common;
using Eleven.Domain.Enums;
using FluentAssertions;
using Xunit;

namespace Eleven.Domain.Tests.Attendance;

public class AttendanceRulesTests
{
    private readonly DateTimeOffset _startsAt = new(2026, 11, 20, 14, 0, 0, TimeSpan.Zero);
    private readonly DateTimeOffset _endsAt = new(2026, 11, 20, 16, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(SessionType.Live, true, true)]
    [InlineData(SessionType.InPerson, true, true)]
    [InlineData(SessionType.Recorded, true, false)]
    [InlineData(SessionType.Live, false, false)]
    [InlineData(SessionType.InPerson, false, false)]
    [InlineData(SessionType.Recorded, false, false)]
    public void IsTrackable_MatchesTrackableSessionMatrix(
        SessionType type,
        bool hasStartsAt,
        bool expected)
    {
        DateTimeOffset? startsAt = hasStartsAt ? _startsAt : null;

        AttendanceRules.IsTrackable(type, startsAt).Should().Be(expected);
    }

    [Fact]
    public void CanMark_ExactlyAtStartsAt_IsAllowed()
    {
        var result = AttendanceRules.CanMark(_startsAt, _startsAt);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void CanMark_OneTickBeforeStartsAt_IsDenied()
    {
        var result = AttendanceRules.CanMark(_startsAt, _startsAt.AddTicks(-1));

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Attendance.SessionNotStarted");
        result.Error.Type.Should().Be(ErrorType.Conflict);
    }

    [Fact]
    public void CanMark_ComparesInUtc_AcrossOffsets()
    {
        // 14:00 UTC == 16:00 UTC+2
        var cairoSameInstant = new DateTimeOffset(2026, 11, 20, 16, 0, 0, TimeSpan.FromHours(2));
        AttendanceRules.CanMark(_startsAt, cairoSameInstant).IsSuccess.Should().BeTrue();
        AttendanceRules.CanMark(_startsAt, cairoSameInstant.AddTicks(-1)).IsFailure.Should().BeTrue();
    }

    [Fact]
    public void CanInstructorEdit_WithEndsAt_AllowsAtDeadlineAndDeniesOneTickAfter()
    {
        var deadline = _endsAt.AddDays(7);

        AttendanceRules.CanInstructorEdit(_startsAt, _endsAt, deadline, windowDays: 7).IsSuccess.Should().BeTrue();

        var after = AttendanceRules.CanInstructorEdit(_startsAt, _endsAt, deadline.AddTicks(1), windowDays: 7);
        after.IsFailure.Should().BeTrue();
        after.Error.Code.Should().Be("Attendance.EditWindowClosed");
        after.Error.Type.Should().Be(ErrorType.Conflict);
    }

    [Fact]
    public void CanInstructorEdit_WithoutEndsAt_UsesStartsAtAsReference()
    {
        var deadline = _startsAt.AddDays(7);

        AttendanceRules.CanInstructorEdit(_startsAt, null, deadline, windowDays: 7).IsSuccess.Should().BeTrue();

        var after = AttendanceRules.CanInstructorEdit(_startsAt, null, deadline.AddTicks(1), windowDays: 7);
        after.IsFailure.Should().BeTrue();
        after.Error.Code.Should().Be("Attendance.EditWindowClosed");
    }

    [Fact]
    public void CanInstructorEdit_WindowDaysZero_IsUnlimited()
    {
        var yearsLater = _endsAt.AddYears(10);

        AttendanceRules.CanInstructorEdit(_startsAt, _endsAt, yearsLater, windowDays: 0).IsSuccess.Should().BeTrue();
        AttendanceRules.CanInstructorEdit(_startsAt, null, yearsLater, windowDays: 0).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void ValidateNotes_AllowsNullAnd500Chars_Rejects501Chars()
    {
        AttendanceRules.ValidateNotes(null).IsSuccess.Should().BeTrue();
        AttendanceRules.ValidateNotes(new string('a', 500)).IsSuccess.Should().BeTrue();

        var tooLong = AttendanceRules.ValidateNotes(new string('a', 501));
        tooLong.IsFailure.Should().BeTrue();
        tooLong.Error.Code.Should().Be("Attendance.NotesTooLong");
        tooLong.Error.Type.Should().Be(ErrorType.Validation);
    }
}

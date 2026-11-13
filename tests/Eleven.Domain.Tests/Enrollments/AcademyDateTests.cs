using Eleven.Domain.Enrollments;
using FluentAssertions;
using Xunit;

namespace Eleven.Domain.Tests.Enrollments;

public class AcademyDateTests
{
    [Fact]
    public void Today_NullTimeZone_ThrowsArgumentNullException()
    {
        var act = () => AcademyDate.Today(DateTimeOffset.UtcNow, null!);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Today_InstantJustBeforeAndJustAfterLocalMidnight_GivesDifferentDates()
    {
        // Custom fixed-offset timezone (+02:00) without tzdata dependency
        var tz = TimeZoneInfo.CreateCustomTimeZone(
            "Test_Plus2",
            TimeSpan.FromHours(2),
            "Test Plus 2",
            "Test Plus 2");

        // Local midnight for 2026-11-14 00:00:00 in +02:00 corresponds to 2026-11-13 22:00:00 UTC
        var instantBeforeMidnight = new DateTimeOffset(2026, 11, 13, 21, 59, 59, TimeSpan.Zero);
        var instantAfterMidnight = new DateTimeOffset(2026, 11, 13, 22, 0, 1, TimeSpan.Zero);

        var dateBefore = AcademyDate.Today(instantBeforeMidnight, tz);
        var dateAfter = AcademyDate.Today(instantAfterMidnight, tz);

        dateBefore.Should().Be(new DateOnly(2026, 11, 13));
        dateAfter.Should().Be(new DateOnly(2026, 11, 14));
        dateBefore.Should().NotBe(dateAfter);
    }

    [Fact]
    public void Today_NegativeOffset_ConvertsToLocalCalendarDayCorrectly()
    {
        // Custom fixed-offset timezone (-05:00)
        var tz = TimeZoneInfo.CreateCustomTimeZone(
            "Test_Minus5",
            TimeSpan.FromHours(-5),
            "Test Minus 5",
            "Test Minus 5");

        // In UTC it is already Nov 14 at 02:00 AM, but locally in -05:00 it is still Nov 13 at 09:00 PM
        var utcInstant = new DateTimeOffset(2026, 11, 14, 2, 0, 0, TimeSpan.Zero);
        var today = AcademyDate.Today(utcInstant, tz);

        today.Should().Be(new DateOnly(2026, 11, 13));
    }
}


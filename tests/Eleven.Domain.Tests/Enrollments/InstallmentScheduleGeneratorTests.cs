using Eleven.Domain.Enrollments;
using FluentAssertions;
using Xunit;

namespace Eleven.Domain.Tests.Enrollments;

public class InstallmentScheduleGeneratorTests
{
    [Fact]
    public void Generate_NullAmounts_ThrowsArgumentNullException()
    {
        var act = () => InstallmentScheduleGenerator.Generate(null!, new DateOnly(2024, 1, 15));
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Generate_EmptyAmounts_ReturnsEmptyList()
    {
        var result = InstallmentScheduleGenerator.Generate(Array.Empty<decimal>(), new DateOnly(2024, 1, 15));
        result.Should().BeEmpty();
    }

    [Fact]
    public void Generate_SingleAmount_ReturnsItemWithFirstDueDate()
    {
        var amounts = new[] { 1500m };
        var firstDueDate = new DateOnly(2024, 5, 10);

        var result = InstallmentScheduleGenerator.Generate(amounts, firstDueDate);

        result.Should().HaveCount(1);
        result[0].Sequence.Should().Be(1);
        result[0].DueDate.Should().Be(new DateOnly(2024, 5, 10));
        result[0].Amount.Should().Be(1500m);
    }

    [Fact]
    public void Generate_AmountsCopiedUnchanged_PreservesExactValuesAndCount()
    {
        var amounts = new[] { 333.34m, 333.33m, 333.33m };
        var firstDueDate = new DateOnly(2024, 6, 1);

        var result = InstallmentScheduleGenerator.Generate(amounts, firstDueDate);

        result.Should().HaveCount(3);
        result.Select(r => r.Amount).Should().Equal(amounts);
        result.Select(r => r.Sequence).Should().Equal(1, 2, 3);
    }

    [Fact]
    public void Generate_ThirtySixAmounts_GeneratesAllItemsWithCorrectMonthlyAdvancement()
    {
        var amounts = Enumerable.Range(1, 36).Select(i => (decimal)i * 100m).ToList();
        var firstDueDate = new DateOnly(2024, 1, 15);

        var result = InstallmentScheduleGenerator.Generate(amounts, firstDueDate);

        result.Should().HaveCount(36);
        for (int i = 0; i < 36; i++)
        {
            result[i].Sequence.Should().Be(i + 1);
            result[i].Amount.Should().Be(amounts[i]);

            // Expected year and month
            int expectedTotalMonths = (2024 * 12 + 0) + i;
            int expectedYear = expectedTotalMonths / 12;
            int expectedMonth = (expectedTotalMonths % 12) + 1;
            result[i].DueDate.Should().Be(new DateOnly(expectedYear, expectedMonth, 15));
        }

        // Final installment check (36th item is 35 months later: Dec 2026)
        result[35].DueDate.Should().Be(new DateOnly(2026, 12, 15));
    }

    [Fact]
    public void Generate_Jan31InLeapYear_AnchorsOriginalDayAndClampsFebTo29AndRecoversToMar31()
    {
        // 2024 is a leap year (Feb has 29 days)
        var amounts = new[] { 100m, 100m, 100m, 100m, 100m };
        var firstDueDate = new DateOnly(2024, 1, 31);

        var result = InstallmentScheduleGenerator.Generate(amounts, firstDueDate);

        result.Should().HaveCount(5);
        result[0].DueDate.Should().Be(new DateOnly(2024, 1, 31)); // Jan 31
        result[1].DueDate.Should().Be(new DateOnly(2024, 2, 29)); // Feb 29 (clamped)
        result[2].DueDate.Should().Be(new DateOnly(2024, 3, 31)); // Mar 31 (anchored to 31, NOT 29!)
        result[3].DueDate.Should().Be(new DateOnly(2024, 4, 30)); // Apr 30 (clamped to 30)
        result[4].DueDate.Should().Be(new DateOnly(2024, 5, 31)); // May 31 (anchored to 31)
    }

    [Fact]
    public void Generate_Jan31InNonLeapYear_AnchorsOriginalDayAndClampsFebTo28AndRecoversToMar31()
    {
        // 2023 is not a leap year (Feb has 28 days)
        var amounts = new[] { 100m, 100m, 100m, 100m };
        var firstDueDate = new DateOnly(2023, 1, 31);

        var result = InstallmentScheduleGenerator.Generate(amounts, firstDueDate);

        result.Should().HaveCount(4);
        result[0].DueDate.Should().Be(new DateOnly(2023, 1, 31)); // Jan 31
        result[1].DueDate.Should().Be(new DateOnly(2023, 2, 28)); // Feb 28 (clamped)
        result[2].DueDate.Should().Be(new DateOnly(2023, 3, 31)); // Mar 31 (anchored to 31, NOT 28!)
        result[3].DueDate.Should().Be(new DateOnly(2023, 4, 30)); // Apr 30 (clamped to 30)
    }

    [Fact]
    public void Generate_DecemberToJanuaryYearRoll_CorrectlyIncrementsYear()
    {
        var amounts = new[] { 250m, 250m, 250m };
        var firstDueDate = new DateOnly(2023, 12, 31);

        var result = InstallmentScheduleGenerator.Generate(amounts, firstDueDate);

        result.Should().HaveCount(3);
        result[0].DueDate.Should().Be(new DateOnly(2023, 12, 31)); // Dec 31, 2023
        result[1].DueDate.Should().Be(new DateOnly(2024, 1, 31));  // Jan 31, 2024 (year roll)
        result[2].DueDate.Should().Be(new DateOnly(2024, 2, 29));  // Feb 29, 2024 (2024 is leap)
    }
}


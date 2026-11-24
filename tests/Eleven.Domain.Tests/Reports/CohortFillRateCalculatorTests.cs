using Eleven.Domain.Reports;
using FluentAssertions;

namespace Eleven.Domain.Tests.Reports;

public class CohortFillRateCalculatorTests
{
    [Fact]
    public void CalculatePercentage_NullCapacity_ReturnsNull()
    {
        CohortFillRateCalculator.CalculatePercentage(10, null).Should().BeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void CalculatePercentage_ZeroOrNegativeCapacity_ReturnsNull(int capacity)
    {
        CohortFillRateCalculator.CalculatePercentage(5, capacity).Should().BeNull();
    }

    [Fact]
    public void CalculatePercentage_ZeroEnrolled_ReturnsZero()
    {
        CohortFillRateCalculator.CalculatePercentage(0, 20).Should().Be(0.00m);
    }

    [Fact]
    public void CalculatePercentage_PartialAndAwayFromZeroRounding_RoundsTo2Decimals()
    {
        CohortFillRateCalculator.CalculatePercentage(1, 3).Should().Be(33.33m);
        CohortFillRateCalculator.CalculatePercentage(2, 3).Should().Be(66.67m);
        CohortFillRateCalculator.CalculatePercentage(1, 8).Should().Be(12.50m);
    }

    [Fact]
    public void CalculatePercentage_FullAndOverCapacity_ReturnsExactPercentage()
    {
        CohortFillRateCalculator.CalculatePercentage(25, 25).Should().Be(100.00m);
        CohortFillRateCalculator.CalculatePercentage(28, 25).Should().Be(112.00m);
    }
}

using Eleven.Domain.Pricing;
using FluentAssertions;
using Xunit;

namespace Eleven.Domain.Tests.Pricing;

public class MoneyMathTests
{
    [Theory]
    [InlineData(10.555, 10.56)]
    [InlineData(10.554, 10.55)]
    [InlineData(10.545, 10.55)]
    [InlineData(10.544, 10.54)]
    [InlineData(0.005, 0.01)]
    [InlineData(0.004, 0.00)]
    [InlineData(0.000, 0.00)]
    [InlineData(100.000, 100.00)]
    [InlineData(99.995, 100.00)]
    [InlineData(99.994, 99.99)]
    public void Round2_Boundaries_RoundsAwayFromZero(decimal input, decimal expected)
    {
        var result = MoneyMath.Round2(input);

        result.Should().Be(expected);
    }
}

using Eleven.Domain.Pricing;
using FluentAssertions;
using Xunit;

namespace Eleven.Domain.Tests.Pricing;

public class InstallmentSplitterTests
{
    [Fact]
    public void Split_OneThousandDividedByThree_DistributesBaseRoundedDownAndRemainderToLast()
    {
        var result = InstallmentSplitter.Split(1000m, 3);

        result.Should().Equal(333.33m, 333.33m, 333.34m);
        result.Sum().Should().Be(1000m);
    }

    [Fact]
    public void Split_OneHundredDividedByTwo_DistributesEqually()
    {
        var result = InstallmentSplitter.Split(100m, 2);

        result.Should().Equal(50.00m, 50.00m);
        result.Sum().Should().Be(100m);
    }

    [Fact]
    public void Split_OneCentDividedByThree_PutsRemainderInLastInstallment()
    {
        var result = InstallmentSplitter.Split(0.01m, 3);

        result.Should().Equal(0.00m, 0.00m, 0.01m);
        result.Sum().Should().Be(0.01m);
    }

    [Fact]
    public void Split_CountOne_ReturnsExactTotalInSingleInstallment()
    {
        var result = InstallmentSplitter.Split(749.99m, 1);

        result.Should().Equal(749.99m);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(12)]
    public void Split_TotalZero_ReturnsExactCountOfZeros(int count)
    {
        var result = InstallmentSplitter.Split(0m, count);

        result.Should().HaveCount(count);
        result.Should().OnlyContain(x => x == 0.00m);
        result.Sum().Should().Be(0m);
    }

    [Theory]
    [InlineData(1234.56, 3)]
    [InlineData(999.99, 4)]
    [InlineData(500.05, 6)]
    [InlineData(2500.00, 12)]
    [InlineData(17.89, 7)]
    [InlineData(0.02, 5)]
    [InlineData(8888.88, 5)]
    [InlineData(123.456, 4)]
    [InlineData(4999.99, 10)]
    public void Split_RandomLookingInputs_SumAlwaysEqualsRoundedTotal(decimal total, int count)
    {
        var roundedTotal = MoneyMath.Round2(total);

        var result = InstallmentSplitter.Split(total, count);

        result.Should().HaveCount(count);
        result.Sum().Should().Be(roundedTotal);
    }

    [Fact]
    public void Split_CountLessThanOne_ThrowsArgumentOutOfRangeException()
    {
        var act = () => InstallmentSplitter.Split(100m, 0);

        act.Should().Throw<ArgumentOutOfRangeException>()
            .WithParameterName("count");
    }

    [Fact]
    public void Split_NegativeTotal_ThrowsArgumentOutOfRangeException()
    {
        var act = () => InstallmentSplitter.Split(-10m, 2);

        act.Should().Throw<ArgumentOutOfRangeException>()
            .WithParameterName("total");
    }
}

using Eleven.Domain.Catalog;
using Eleven.Domain.Enums;
using FluentAssertions;
using Xunit;

namespace Eleven.Domain.Tests.Catalog;

public class CohortCapacityRulesTests
{
    [Fact]
    public void CanReserve_WhenOpenAndBelowCapacity_ReturnsSuccess()
    {
        // Boundary: capacity - 1
        var result = CohortCapacityRules.CanReserve(capacity: 10, enrolled: 9, status: CohortStatus.Open);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void CanReserve_WhenOpenAndExactlyAtCapacity_ReturnsAtCapacityError()
    {
        // Boundary: capacity
        var result = CohortCapacityRules.CanReserve(capacity: 10, enrolled: 10, status: CohortStatus.Open);

        result.IsSuccess.Should().BeFalse();
        result.Error.Code.Should().Be("Cohort.AtCapacity");
    }

    [Fact]
    public void CanReserve_WhenOpenAndOverCapacity_ReturnsAtCapacityError()
    {
        // Over capacity
        var result = CohortCapacityRules.CanReserve(capacity: 10, enrolled: 11, status: CohortStatus.Open);

        result.IsSuccess.Should().BeFalse();
        result.Error.Code.Should().Be("Cohort.AtCapacity");
    }

    [Theory]
    [InlineData(CohortStatus.Draft)]
    [InlineData(CohortStatus.InProgress)]
    [InlineData(CohortStatus.Completed)]
    [InlineData(CohortStatus.Cancelled)]
    public void CanReserve_WhenNotOpen_ReturnsNotOpenError(CohortStatus closedStatus)
    {
        var result = CohortCapacityRules.CanReserve(capacity: 10, enrolled: 5, status: closedStatus);

        result.IsSuccess.Should().BeFalse();
        result.Error.Code.Should().Be("Cohort.NotOpen");
    }

    [Fact]
    public void CanReserve_WhenCapacityIsNull_AllowsReservationIfOpen()
    {
        var result = CohortCapacityRules.CanReserve(capacity: null, enrolled: 100, status: CohortStatus.Open);

        result.IsSuccess.Should().BeTrue();
    }

    [Theory]
    [InlineData(10, 5, true)]
    [InlineData(5, 5, true)]
    [InlineData(4, 5, false)]
    [InlineData(0, 0, false)]
    [InlineData(-1, 0, false)]
    public void IsValidCapacity_EvaluatesCorrectly(int capacity, int enrolled, bool expected)
    {
        var result = CohortCapacityRules.IsValidCapacity(capacity, enrolled);

        result.Should().Be(expected);
    }

    [Fact]
    public void IsValidCapacity_WhenCapacityIsNull_ReturnsTrue()
    {
        var result = CohortCapacityRules.IsValidCapacity(null, enrolled: 50);

        result.Should().BeTrue();
    }
}

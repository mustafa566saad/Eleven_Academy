using Eleven.Domain.Evaluations;
using FluentAssertions;

namespace Eleven.Domain.Tests.Evaluations;

public class ProgressBuilderTests
{
    [Fact]
    public void Build_EmptyInput_ReturnsEmptyList()
    {
        ProgressBuilder.Build([]).Should().BeEmpty();
    }

    [Fact]
    public void Build_OrdersSeriesByDisplayOrderAndPointsByDateThenCreatedAtKeepingDuplicates()
    {
        var c1 = Guid.NewGuid();
        var c2 = Guid.NewGuid();
        var d1 = new DateOnly(2026, 6, 1);
        var d2 = new DateOnly(2026, 6, 5);
        var t1 = new DateTimeOffset(2026, 6, 5, 9, 0, 0, TimeSpan.Zero);
        var t2 = new DateTimeOffset(2026, 6, 5, 11, 0, 0, TimeSpan.Zero);

        var rows = new List<ProgressRow>
        {
            new(c2, "Second Criterion", 20m, 2, d1, t1, 15m),
            new(c1, "First Criterion", 10m, 1, d2, t2, 9m),
            new(c1, "First Criterion", 10m, 1, d1, t1, 6m),
            new(c1, "First Criterion", 10m, 1, d2, t1, 7m)
        };

        var result = ProgressBuilder.Build(rows);

        result.Should().HaveCount(2);
        result[0].CriterionId.Should().Be(c1);
        result[0].CriterionName.Should().Be("First Criterion");
        result[0].MaxScore.Should().Be(10m);
        result[0].DataPoints.Should().ContainInOrder(
            new ProgressDataPoint(d1, 6m),
            new ProgressDataPoint(d2, 7m),
            new ProgressDataPoint(d2, 9m));

        result[1].CriterionId.Should().Be(c2);
        result[1].DataPoints.Should().ContainSingle(p => p.Date == d1 && p.Score == 15m);
    }
}

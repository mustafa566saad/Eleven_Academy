namespace Eleven.Domain.Evaluations;

public static class ProgressBuilder
{
    public static IReadOnlyList<CriterionProgressSeries> Build(IReadOnlyList<ProgressRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        if (rows.Count == 0)
        {
            return [];
        }

        return rows
            .GroupBy(r => r.CriterionId)
            .Select(g =>
            {
                var first = g.First();
                var dataPoints = g
                    .OrderBy(r => r.EvaluationDate)
                    .ThenBy(r => r.CreatedAt)
                    .Select(r => new ProgressDataPoint(r.EvaluationDate, r.Score))
                    .ToList();

                return new
                {
                    first.DisplayOrder,
                    Series = new CriterionProgressSeries(
                        g.Key,
                        first.CriterionName,
                        first.MaxScore,
                        dataPoints)
                };
            })
            .OrderBy(x => x.DisplayOrder)
            .ThenBy(x => x.Series.CriterionName, StringComparer.Ordinal)
            .ThenBy(x => x.Series.CriterionId)
            .Select(x => x.Series)
            .ToList();
    }
}

namespace Eleven.Domain.Evaluations;

public sealed record CriterionSpec(Guid CriterionId, decimal MaxScore, bool IsActive);

public sealed record ScoreInput(Guid CriterionId, decimal Score, string? Comment = null);

public sealed record ScoreValidationProblem(string Field, string Message);

public sealed record VisibilityTransitionResult(
    bool IsVisible,
    DateTimeOffset? PublishedAt,
    bool JustPublished);

public sealed record ProgressRow(
    Guid CriterionId,
    string CriterionName,
    decimal MaxScore,
    int DisplayOrder,
    DateOnly EvaluationDate,
    DateTimeOffset CreatedAt,
    decimal Score);

public sealed record ProgressDataPoint(DateOnly Date, decimal Score);

public sealed record CriterionProgressSeries(
    Guid CriterionId,
    string CriterionName,
    decimal MaxScore,
    IReadOnlyList<ProgressDataPoint> DataPoints);

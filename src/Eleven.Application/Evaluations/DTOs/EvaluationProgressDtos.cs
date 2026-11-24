namespace Eleven.Application.Evaluations.DTOs;

public sealed record EvaluationProgressQuery(
    Guid? CohortId = null,
    DateOnly? From = null,
    DateOnly? To = null);

public sealed record ProgressPointDto(
    DateOnly Date,
    decimal Score);

public sealed record CriterionProgressDto(
    Guid CriterionId,
    string CriterionName,
    decimal MaxScore,
    IReadOnlyList<ProgressPointDto> DataPoints);

public sealed record EvaluationProgressResponse(
    IReadOnlyList<CriterionProgressDto> Series);

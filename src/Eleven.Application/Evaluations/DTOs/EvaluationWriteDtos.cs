namespace Eleven.Application.Evaluations.DTOs;

public sealed record ScoreInputDto(
    Guid CriterionId,
    decimal Score,
    string? Comment = null);

public sealed record CreateEvaluationRequest(
    Guid CohortId,
    Guid StudentId,
    Guid RubricId,
    DateOnly EvaluationDate,
    string? Comments = null,
    bool IsVisible = false,
    IReadOnlyList<ScoreInputDto>? Scores = null);

public sealed record EvaluationScoreResponse(
    Guid CriterionId,
    string CriterionName,
    decimal MaxScore,
    decimal Score,
    string? Comment);

public sealed record EvaluationDetailResponse(
    Guid Id,
    Guid CohortId,
    Guid StudentId,
    string StudentName,
    Guid RubricId,
    string RubricName,
    string EvaluatorUserId,
    DateOnly EvaluationDate,
    string? Comments,
    bool IsVisible,
    DateTimeOffset? PublishedAt,
    decimal? OverallPercentage,
    IReadOnlyList<EvaluationScoreResponse> Scores,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    string RowVersion = "");

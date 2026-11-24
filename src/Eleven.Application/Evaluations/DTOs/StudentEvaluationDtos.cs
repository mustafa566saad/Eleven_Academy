namespace Eleven.Application.Evaluations.DTOs;

public sealed record StudentEvaluationsQuery(
    Guid? CohortId = null,
    DateOnly? From = null,
    DateOnly? To = null,
    int Page = 1,
    int PageSize = 20);

public sealed record StudentEvaluationListItemDto(
    Guid Id,
    Guid CohortId,
    string CohortCode,
    string CourseTitle,
    string RubricName,
    DateOnly EvaluationDate,
    DateTimeOffset? PublishedAt,
    decimal? OverallPercentage,
    string? Comments);

public sealed record StudentEvaluationScoreDto(
    Guid CriterionId,
    string CriterionName,
    decimal MaxScore,
    decimal Score,
    string? Comment);

public sealed record StudentEvaluationDetailDto(
    Guid Id,
    Guid CohortId,
    string CohortCode,
    string CourseTitle,
    string RubricName,
    string EvaluatorName,
    DateOnly EvaluationDate,
    string? Comments,
    DateTimeOffset? PublishedAt,
    decimal? OverallPercentage,
    IReadOnlyList<StudentEvaluationScoreDto> Scores);

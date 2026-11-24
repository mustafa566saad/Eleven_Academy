namespace Eleven.Application.Evaluations.DTOs;

public sealed record InstructorEvaluationsQuery(
    Guid? StudentId = null,
    Guid? RubricId = null,
    bool? IsVisible = null,
    DateOnly? From = null,
    DateOnly? To = null,
    int Page = 1,
    int PageSize = 20);

public sealed record InstructorEvaluationListItemDto(
    Guid Id,
    Guid StudentId,
    string StudentName,
    Guid RubricId,
    string RubricName,
    DateOnly EvaluationDate,
    bool IsVisible,
    DateTimeOffset? PublishedAt,
    decimal? OverallPercentage,
    DateTimeOffset CreatedAt);

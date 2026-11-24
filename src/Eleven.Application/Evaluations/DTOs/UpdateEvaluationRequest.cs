namespace Eleven.Application.Evaluations.DTOs;

public sealed record UpdateEvaluationRequest(
    DateOnly EvaluationDate,
    string? Comments,
    bool IsVisible,
    string? RowVersion,
    IReadOnlyList<ScoreInputDto>? Scores);

namespace Eleven.Application.Evaluations.DTOs;

public sealed record RubricResponse(
    Guid Id,
    Guid CourseId,
    string Name,
    string? Description,
    bool IsActive,
    int CriteriaCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

public sealed record CreateRubricRequest(
    string? Name,
    string? Description = null,
    bool IsActive = true);

public sealed record UpdateRubricRequest(
    string? Name,
    string? Description = null,
    bool IsActive = true);

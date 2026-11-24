namespace Eleven.Application.Evaluations.DTOs;

public sealed record CriterionTranslationDto(
    string LanguageCode,
    string Name,
    string? Description = null);

public sealed record CriterionResponse(
    Guid Id,
    Guid RubricId,
    decimal MaxScore,
    bool IsActive,
    int DisplayOrder,
    bool HasScores,
    IReadOnlyList<CriterionTranslationDto> Translations,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

public sealed record CreateCriterionRequest(
    decimal MaxScore,
    bool IsActive,
    IReadOnlyList<CriterionTranslationDto>? Translations);

public sealed record UpdateCriterionRequest(
    decimal MaxScore,
    bool IsActive,
    IReadOnlyList<CriterionTranslationDto>? Translations);

public sealed record ReorderCriteriaRequest(
    IReadOnlyList<Guid>? OrderedIds);

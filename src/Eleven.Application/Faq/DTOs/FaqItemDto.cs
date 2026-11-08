namespace Eleven.Application.Faq.DTOs;

/// <summary>
/// Data transfer object for a FAQ item.
/// </summary>
public record FaqItemDto(
    Guid Id,
    string Question,
    string Answer,
    int DisplayOrder,
    bool IsPublished,
    DateTimeOffset CreatedAt,
    IReadOnlyList<FaqItemTranslationDto> Translations);

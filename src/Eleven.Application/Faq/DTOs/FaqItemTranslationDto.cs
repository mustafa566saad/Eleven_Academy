namespace Eleven.Application.Faq.DTOs;

/// <summary>
/// Translation payload for a FAQ item.
/// </summary>
public record FaqItemTranslationDto(
    string LanguageCode,
    string Question,
    string Answer);

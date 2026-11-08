namespace Eleven.Application.Faq.DTOs;

/// <summary>
/// Translation payload for a FAQ item.
/// </summary>
/// <param name="LanguageCode" example="ar">Two-letter language code (e.g. 'ar' or 'en').</param>
/// <param name="Question" example="ما هي شروط الالتحاق بالأكاديمية؟">Frequently asked question.</param>
/// <param name="Answer" example="اجتياز اختبار القبول والمقابلة الشخصية.">Detailed answer to the question.</param>
public record FaqItemTranslationDto(
    string LanguageCode,
    string Question,
    string Answer);

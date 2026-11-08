using Eleven.Domain.Common;

namespace Eleven.Domain.Entities;

/// <summary>
/// Localized translation for a FAQ item.
/// </summary>
public class FaqItemTranslation : ITranslation
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid FaqItemId { get; set; }

    public FaqItem FaqItem { get; set; } = null!;

    /// <summary>
    /// ISO 639-1 language code (e.g. "ar", "en").
    /// </summary>
    public string LanguageCode { get; set; } = string.Empty;

    /// <summary>
    /// The frequently asked question.
    /// </summary>
    public string Question { get; set; } = string.Empty;

    /// <summary>
    /// The answer to the question.
    /// </summary>
    public string Answer { get; set; } = string.Empty;
}

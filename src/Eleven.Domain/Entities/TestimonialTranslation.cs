using Eleven.Domain.Common;

namespace Eleven.Domain.Entities;

/// <summary>
/// Localized translation for a testimonial.
/// </summary>
public class TestimonialTranslation : ITranslation
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid TestimonialId { get; set; }

    public Testimonial Testimonial { get; set; } = null!;

    /// <summary>
    /// ISO 639-1 language code (e.g. "ar", "en").
    /// </summary>
    public string LanguageCode { get; set; } = string.Empty;

    /// <summary>
    /// Localized testimonial review/content text.
    /// </summary>
    public string Content { get; set; } = string.Empty;

    /// <summary>
    /// Localized professional title or position of the author (e.g. "Senior Software Engineer").
    /// </summary>
    public string? AuthorTitle { get; set; }
}

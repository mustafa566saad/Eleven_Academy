namespace Eleven.Domain.Entities;

/// <summary>
/// Represents a student or client testimonial.
/// </summary>
public class Testimonial
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>
    /// Name of the testimonial author.
    /// </summary>
    public string AuthorName { get; set; } = string.Empty;

    /// <summary>
    /// Optional storage key of the author's photo.
    /// </summary>
    public string? PhotoStorageKey { get; set; }

    /// <summary>
    /// Sort display order.
    /// </summary>
    public int DisplayOrder { get; set; }

    /// <summary>
    /// Whether the testimonial is published and publicly visible.
    /// </summary>
    public bool IsPublished { get; set; } = true;

    /// <summary>
    /// Timestamp when the testimonial was created in UTC.
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// Localized translations for the testimonial content and author title.
    /// </summary>
    public ICollection<TestimonialTranslation> Translations { get; set; } = new List<TestimonialTranslation>();
}

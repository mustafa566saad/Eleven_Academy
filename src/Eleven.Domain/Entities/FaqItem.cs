namespace Eleven.Domain.Entities;

/// <summary>
/// Represents a frequently asked question item.
/// </summary>
public class FaqItem
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>
    /// Sort display order.
    /// </summary>
    public int DisplayOrder { get; set; }

    /// <summary>
    /// Whether the FAQ item is published and publicly visible.
    /// </summary>
    public bool IsPublished { get; set; } = true;

    /// <summary>
    /// Timestamp when the FAQ item was created in UTC.
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// Localized translations for the question and answer.
    /// </summary>
    public ICollection<FaqItemTranslation> Translations { get; set; } = new List<FaqItemTranslation>();
}

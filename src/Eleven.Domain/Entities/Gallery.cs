namespace Eleven.Domain.Entities;

/// <summary>
/// Represents a public gallery image item.
/// </summary>
public class Gallery
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>
    /// Storage key of the image under folder public/gallery.
    /// </summary>
    public string FileKey { get; set; } = string.Empty;

    /// <summary>
    /// Display sort order of the image.
    /// </summary>
    public int DisplayOrder { get; set; }

    /// <summary>
    /// Timestamp when the gallery item was created in UTC.
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

namespace Eleven.Application.Gallery.DTOs;

/// <summary>
/// Data transfer object representing a public gallery image.
/// </summary>
public record GalleryDto(
    Guid Id,
    string FileKey,
    string Url,
    int DisplayOrder,
    DateTimeOffset CreatedAt);

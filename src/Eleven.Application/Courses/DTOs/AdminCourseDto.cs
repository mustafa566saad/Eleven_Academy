namespace Eleven.Application.Courses.DTOs;

/// <summary>
/// Detailed course representation for administrative management.
/// </summary>
/// <param name="Id">Course unique identifier.</param>
/// <param name="Slug">URL-friendly unique course slug.</param>
/// <param name="ThumbnailKey">Storage key for course thumbnail image.</param>
/// <param name="ThumbnailUrl">Public URL to retrieve course thumbnail image.</param>
/// <param name="DisplayOrder">Display sort order in catalogs.</param>
/// <param name="IsPublished">Whether visible in the public catalog.</param>
/// <param name="CreatedAt">Creation timestamp in UTC.</param>
/// <param name="UpdatedAt">Last modification timestamp in UTC.</param>
/// <param name="Translations">Localized course content collection.</param>
public record AdminCourseDto(
    Guid Id,
    string Slug,
    string? ThumbnailKey,
    string? ThumbnailUrl,
    int DisplayOrder,
    bool IsPublished,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    IReadOnlyList<CourseTranslationDto> Translations);


namespace Eleven.Application.Testimonials.DTOs;

/// <summary>
/// Data transfer object for a testimonial.
/// </summary>
public record TestimonialDto(
    Guid Id,
    string AuthorName,
    string? AuthorTitle,
    string Content,
    string? PhotoStorageKey,
    string? PhotoUrl,
    int DisplayOrder,
    bool IsPublished,
    DateTimeOffset CreatedAt,
    IReadOnlyList<TestimonialTranslationDto> Translations);

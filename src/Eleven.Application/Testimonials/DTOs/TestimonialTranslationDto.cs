namespace Eleven.Application.Testimonials.DTOs;

/// <summary>
/// Translation payload for a testimonial.
/// </summary>
public record TestimonialTranslationDto(
    string LanguageCode,
    string Content,
    string? AuthorTitle);

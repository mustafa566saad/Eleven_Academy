namespace Eleven.Application.Testimonials.DTOs;

/// <summary>
/// Translation payload for a testimonial.
/// </summary>
/// <param name="LanguageCode" example="ar">Two-letter language code (e.g. 'ar' or 'en').</param>
/// <param name="Content" example="دورة متميزة أثرت مسيرتي المهنية">Testimonial review text.</param>
/// <param name="AuthorTitle" example="مهندس برمجيات">Localized professional title or position.</param>
public record TestimonialTranslationDto(
    string LanguageCode,
    string Content,
    string? AuthorTitle);

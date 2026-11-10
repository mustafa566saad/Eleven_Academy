namespace Eleven.Application.Courses.DTOs;

/// <summary>
/// Data transfer object for localized course information.
/// </summary>
/// <param name="LanguageCode">Two-letter ISO language code (e.g. "ar", "en").</param>
/// <param name="Title">Localized title of the course.</param>
/// <param name="Description">Detailed description of the course.</param>
/// <param name="ShortDescription">Brief promotional or catalog summary.</param>
/// <param name="WhatYouLearn">Summary or curriculum bullet points of outcomes.</param>
public record CourseTranslationDto(
    string LanguageCode,
    string Title,
    string Description,
    string? ShortDescription = null,
    string? WhatYouLearn = null);


namespace Eleven.Application.Instructors.DTOs;

/// <summary>
/// Data transfer object for localized instructor profile information.
/// </summary>
/// <param name="LanguageCode">Two-letter ISO language code (e.g. "ar", "en").</param>
/// <param name="Name">Full name of the instructor.</param>
/// <param name="Bio">Biographical summary.</param>
/// <param name="Specialization">Subject matter specialization or title.</param>
public record InstructorTranslationDto(
    string LanguageCode,
    string Name,
    string? Bio,
    string? Specialization);

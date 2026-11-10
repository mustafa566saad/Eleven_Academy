namespace Eleven.Application.Instructors.DTOs;

/// <summary>
/// Publicly visible instructor profile resolved for the requested client language.
/// </summary>
/// <param name="Id">Unique identifier.</param>
/// <param name="Name">Localized name of the instructor.</param>
/// <param name="Bio">Localized biography.</param>
/// <param name="Specialization">Localized title or area of specialization.</param>
/// <param name="PhotoUrl">Public URL to the instructor's photo.</param>
/// <param name="DisplayOrder">Sort display order.</param>
public record InstructorDto(
    Guid Id,
    string Name,
    string? Bio,
    string? Specialization,
    string? PhotoUrl,
    int DisplayOrder);

namespace Eleven.Application.Instructors.DTOs;

/// <summary>
/// Detailed instructor representation for administrative management.
/// </summary>
/// <param name="Id">Unique identifier.</param>
/// <param name="UserId">Optional linked user account identifier.</param>
/// <param name="PhotoKey">Internal storage key for the instructor's photo.</param>
/// <param name="PhotoUrl">Publicly resolvable URL for the instructor's photo.</param>
/// <param name="DisplayOrder">Display sort order.</param>
/// <param name="IsActive">Whether visible in the public catalog.</param>
/// <param name="CreatedAt">Creation timestamp in UTC.</param>
/// <param name="UpdatedAt">Last modification timestamp in UTC.</param>
/// <param name="Translations">Complete collection of localized instructor content.</param>
public record AdminInstructorDto(
    Guid Id,
    Guid? UserId,
    string? PhotoKey,
    string? PhotoUrl,
    int DisplayOrder,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    IReadOnlyList<InstructorTranslationDto> Translations);

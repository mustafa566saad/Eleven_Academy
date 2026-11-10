namespace Eleven.Application.Courses.DTOs;

/// <summary>
/// Representation of an instructor assigned to a course.
/// </summary>
/// <param name="InstructorId">Instructor unique identifier.</param>
/// <param name="Name">Display name of the instructor.</param>
/// <param name="PhotoKey">Internal storage key for photo.</param>
/// <param name="PhotoUrl">Public URL to view instructor photo.</param>
/// <param name="DisplayOrder">Display sort order within the course.</param>
/// <param name="IsPrimary">Whether this instructor is the primary/lead instructor.</param>
public record CourseInstructorDto(
    Guid InstructorId,
    string Name,
    string? PhotoKey,
    string? PhotoUrl,
    int DisplayOrder,
    bool IsPrimary);


using Eleven.Application.Courses.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

/// <summary>
/// Service interface governing course-instructor assignments.
/// </summary>
public interface ICourseInstructorService
{
    /// <summary>
    /// Retrieves the ordered list of instructors assigned to a course.
    /// </summary>
    Task<Result<IReadOnlyList<CourseInstructorDto>>> GetInstructorsAsync(
        Guid courseId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically replaces the course instructors with the provided ordered instructor identifiers.
    /// </summary>
    Task<Result<IReadOnlyList<CourseInstructorDto>>> AssignInstructorsAsync(
        Guid courseId,
        IReadOnlyList<Guid> instructorIds,
        CancellationToken cancellationToken = default);
}


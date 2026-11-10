using Eleven.Application.Courses.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

/// <summary>
/// Service interface governing read-only public catalog queries.
/// </summary>
public interface ICatalogQueryService
{
    /// <summary>
    /// Retrieves a paginated list of published courses localized for the requested language.
    /// </summary>
    Task<Result<PagedResult<CourseDto>>> GetPublicCoursesAsync(
        string language,
        string? q,
        Guid? instructorId,
        string? slug,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves the detailed view of a published course with its active instructors.
    /// </summary>
    Task<Result<CourseDetailDto>> GetPublicCourseByIdAsync(
        Guid id,
        string language,
        CancellationToken cancellationToken = default);
}

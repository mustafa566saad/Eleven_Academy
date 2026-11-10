using Eleven.Application.Courses.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

/// <summary>
/// Service interface governing course catalog operations.
/// </summary>
public interface ICourseService
{
    Task<Result<PagedResult<AdminCourseDto>>> GetAdminCoursesAsync(
        bool? isPublished,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result<AdminCourseDto>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Result<AdminCourseDto>> CreateAsync(
        string slug,
        bool isPublished,
        int? displayOrder,
        IReadOnlyList<CourseTranslationDto> translations,
        CancellationToken cancellationToken = default);

    Task<Result<AdminCourseDto>> UpdateAsync(
        Guid id,
        string slug,
        bool isPublished,
        int displayOrder,
        IReadOnlyList<CourseTranslationDto> translations,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default);
}


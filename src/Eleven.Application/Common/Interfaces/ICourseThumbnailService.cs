using Eleven.Application.Courses.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

/// <summary>
/// Service interface governing course thumbnail image management.
/// </summary>
public interface ICourseThumbnailService
{
    /// <summary>
    /// Uploads or replaces a course's thumbnail image under public/courses.
    /// </summary>
    Task<Result<AdminCourseDto>> UploadThumbnailAsync(
        Guid id,
        Stream stream,
        string fileName,
        string contentType,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes the course's thumbnail image from storage and resets the entity key.
    /// </summary>
    Task<Result> DeleteThumbnailAsync(
        Guid id,
        CancellationToken cancellationToken = default);
}


using Eleven.Application.Common.Interfaces;
using Eleven.Application.Courses.DTOs;
using Eleven.Application.Courses.Mappers;
using Eleven.Domain.Common;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Eleven.Infrastructure.Catalog;

public class CourseThumbnailService : ICourseThumbnailService
{
    private const string ThumbnailFolder = "public/courses";
    private readonly ElevenDbContext _dbContext;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly IEntityImageUploadService _imageUploadService;
    private readonly ILogger<CourseThumbnailService> _logger;

    public CourseThumbnailService(
        ElevenDbContext dbContext,
        IDateTimeProvider dateTimeProvider,
        IEntityImageUploadService imageUploadService,
        ILogger<CourseThumbnailService> logger)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _dateTimeProvider = dateTimeProvider ?? throw new ArgumentNullException(nameof(dateTimeProvider));
        _imageUploadService = imageUploadService ?? throw new ArgumentNullException(nameof(imageUploadService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<Result<AdminCourseDto>> UploadThumbnailAsync(
        Guid id,
        Stream stream,
        string fileName,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        var course = await _dbContext.Courses
            .Include(c => c.Translations)
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

        if (course is null)
        {
            return Result.Failure<AdminCourseDto>(
                Error.NotFound("Course.NotFound", $"Course with ID '{id}' was not found."));
        }

        var oldKey = course.ThumbnailKey;
        var uploadResult = await _imageUploadService.UploadImageAsync(
            stream,
            fileName,
            contentType,
            ThumbnailFolder,
            oldKey,
            cancellationToken);

        if (!uploadResult.IsSuccess)
        {
            return Result.Failure<AdminCourseDto>(uploadResult.Error);
        }

        course.ThumbnailKey = uploadResult.Value;
        course.UpdatedAt = _dateTimeProvider.UtcNow;
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Updated thumbnail for course {CourseId} -> {ThumbnailKey}", course.Id, course.ThumbnailKey);
        return Result.Success(CourseMapper.ToAdminDto(course));
    }

    public async Task<Result> DeleteThumbnailAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var course = await _dbContext.Courses
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

        if (course is null)
        {
            return Result.Failure(
                Error.NotFound("Course.NotFound", $"Course with ID '{id}' was not found."));
        }

        if (!string.IsNullOrWhiteSpace(course.ThumbnailKey))
        {
            var deleteResult = await _imageUploadService.DeleteImageAsync(course.ThumbnailKey, cancellationToken);
            if (!deleteResult.IsSuccess)
            {
                return deleteResult;
            }

            course.ThumbnailKey = null;
            course.UpdatedAt = _dateTimeProvider.UtcNow;
            await _dbContext.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("Deleted thumbnail for course {CourseId}", course.Id);
        }

        return Result.Success();
    }
}


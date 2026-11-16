using Eleven.Application.Common.Interfaces;
using Eleven.Application.Courses.DTOs;
using Eleven.Domain.Common;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Eleven.Infrastructure.Catalog;

public class CatalogQueryService : ICatalogQueryService
{
    private readonly ElevenDbContext _dbContext;
    private readonly ILogger<CatalogQueryService> _logger;

    public CatalogQueryService(
        ElevenDbContext dbContext,
        ILogger<CatalogQueryService> logger)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<Result<PagedResult<CourseDto>>> GetPublicCoursesAsync(
        string language,
        string? q,
        Guid? instructorId,
        string? slug,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var lang = (language ?? "ar").Trim().ToLowerInvariant();

        var baseQuery = _dbContext.Courses
            .AsNoTracking()
            .Where(c => c.IsPublished);

        if (!string.IsNullOrWhiteSpace(slug))
        {
            var normalizedSlug = slug.Trim().ToLowerInvariant();
            baseQuery = baseQuery.Where(c => c.Slug == normalizedSlug);
        }

        if (instructorId.HasValue)
        {
            baseQuery = baseQuery.Where(c => c.Instructors.Any(ci => ci.InstructorId == instructorId.Value));
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var trimmedQ = q.Trim();
            baseQuery = baseQuery.Where(c => c.Translations.Any(t =>
                (t.LanguageCode == lang || t.LanguageCode == "ar") &&
                t.Title.Contains(trimmedQ)));
        }

        var totalCount = await baseQuery.CountAsync(cancellationToken);

        var items = await baseQuery
            .OrderBy(c => c.DisplayOrder)
            .ThenBy(c => c.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(c => new CourseDto(
                c.Id,
                c.Slug,
                c.Translations.Where(t => t.LanguageCode == lang).Select(t => t.Title).FirstOrDefault()
                    ?? c.Translations.Where(t => t.LanguageCode == "ar").Select(t => t.Title).FirstOrDefault() ?? string.Empty,
                c.Translations.Where(t => t.LanguageCode == lang).Select(t => t.ShortDescription).FirstOrDefault()
                    ?? c.Translations.Where(t => t.LanguageCode == "ar").Select(t => t.ShortDescription).FirstOrDefault(),
                c.Translations.Where(t => t.LanguageCode == lang).Select(t => t.Description).FirstOrDefault()
                    ?? c.Translations.Where(t => t.LanguageCode == "ar").Select(t => t.Description).FirstOrDefault() ?? string.Empty,
                !string.IsNullOrWhiteSpace(c.ThumbnailKey) ? "/api/v1/files/" + c.ThumbnailKey : null,
                c.DisplayOrder))
            .ToListAsync(cancellationToken);

        return Result.Success(new PagedResult<CourseDto>(items, totalCount, page, pageSize));
    }

    public async Task<Result<CourseDetailDto>> GetPublicCourseByIdAsync(
        Guid id,
        string language,
        CancellationToken cancellationToken = default)
    {
        var lang = (language ?? "ar").Trim().ToLowerInvariant();

        var course = await _dbContext.Courses
            .AsNoTracking()
            .Where(c => c.Id == id && c.IsPublished)
            .Select(c => new CourseDetailDto(
                c.Id,
                c.Slug,
                c.Translations.Where(t => t.LanguageCode == lang).Select(t => t.Title).FirstOrDefault()
                    ?? c.Translations.Where(t => t.LanguageCode == "ar").Select(t => t.Title).FirstOrDefault() ?? string.Empty,
                c.Translations.Where(t => t.LanguageCode == lang).Select(t => t.Description).FirstOrDefault()
                    ?? c.Translations.Where(t => t.LanguageCode == "ar").Select(t => t.Description).FirstOrDefault() ?? string.Empty,
                c.Translations.Where(t => t.LanguageCode == lang).Select(t => t.ShortDescription).FirstOrDefault()
                    ?? c.Translations.Where(t => t.LanguageCode == "ar").Select(t => t.ShortDescription).FirstOrDefault(),
                c.Translations.Where(t => t.LanguageCode == lang).Select(t => t.WhatYouLearn).FirstOrDefault()
                    ?? c.Translations.Where(t => t.LanguageCode == "ar").Select(t => t.WhatYouLearn).FirstOrDefault(),
                !string.IsNullOrWhiteSpace(c.ThumbnailKey) ? "/api/v1/files/" + c.ThumbnailKey : null,
                c.DisplayOrder,
                c.Instructors
                    .Where(ci => ci.Instructor != null && ci.Instructor.IsActive)
                    .OrderBy(ci => ci.DisplayOrder)
                    .Select(ci => new CourseInstructorPublicDto(
                        ci.InstructorId,
                        ci.Instructor!.Translations.Where(t => t.LanguageCode == lang).Select(t => t.Name).FirstOrDefault()
                            ?? ci.Instructor.Translations.Where(t => t.LanguageCode == "ar").Select(t => t.Name).FirstOrDefault() ?? string.Empty,
                        !string.IsNullOrWhiteSpace(ci.Instructor.PhotoKey) ? "/api/v1/files/" + ci.Instructor.PhotoKey : null,
                        ci.DisplayOrder,
                        ci.IsPrimary))
                    .ToList()))
            .FirstOrDefaultAsync(cancellationToken);

        if (course is null)
        {
            return Result.Failure<CourseDetailDto>(
                Error.NotFound("Course.NotFound", $"Course with ID '{id}' was not found or is not published."));
        }

        return Result.Success(course);
    }
}

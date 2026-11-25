using Eleven.Application.Common.Interfaces;
using Eleven.Application.Courses.DTOs;
using Eleven.Application.Courses.Mappers;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Eleven.Infrastructure.Catalog;

public class CourseService : ICourseService
{
    private readonly ElevenDbContext _dbContext;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly IDisplayOrderReorderer _displayOrderReorderer;
    private readonly ILogger<CourseService> _logger;
    private readonly ICurrentUserService _currentUserService;

    public CourseService(
        ElevenDbContext dbContext,
        IDateTimeProvider dateTimeProvider,
        IDisplayOrderReorderer displayOrderReorderer,
        ILogger<CourseService> logger,
        ICurrentUserService currentUserService)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _dateTimeProvider = dateTimeProvider ?? throw new ArgumentNullException(nameof(dateTimeProvider));
        _displayOrderReorderer = displayOrderReorderer ?? throw new ArgumentNullException(nameof(displayOrderReorderer));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
    }

    private bool IsStudentOnlyCaller() =>
        _currentUserService.IsAuthenticated
        && _currentUserService.Roles.Contains(Roles.Student, StringComparer.OrdinalIgnoreCase)
        && !_currentUserService.Roles.Contains(Roles.Admin, StringComparer.OrdinalIgnoreCase)
        && !_currentUserService.Roles.Contains(Roles.SuperAdmin, StringComparer.OrdinalIgnoreCase)
        && !_currentUserService.Roles.Contains(Roles.Instructor, StringComparer.OrdinalIgnoreCase);

    public async Task<Result<PagedResult<AdminCourseDto>>> GetAdminCoursesAsync(
        bool? isPublished,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        if (IsStudentOnlyCaller())
        {
            return Result.Failure<PagedResult<AdminCourseDto>>(
                Error.Forbidden("Access.Forbidden", "Students cannot access administrative course listings."));
        }

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _dbContext.Courses
            .AsNoTracking();

        if (isPublished.HasValue)
        {
            query = query.Where(c => c.IsPublished == isPublished.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderBy(c => c.DisplayOrder)
            .ThenBy(c => c.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Include(c => c.Translations)
            .ToListAsync(cancellationToken);

        var dtos = items.Select(CourseMapper.ToAdminDto).ToList();
        return Result.Success(new PagedResult<AdminCourseDto>(dtos, totalCount, page, pageSize));
    }

    public async Task<Result<AdminCourseDto>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        if (IsStudentOnlyCaller())
        {
            return Result.Failure<AdminCourseDto>(
                Error.Forbidden("Access.Forbidden", "Students cannot access administrative course details."));
        }

        var course = await _dbContext.Courses
            .Include(c => c.Translations)
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

        if (course is null)
        {
            return Result.Failure<AdminCourseDto>(
                Error.NotFound("Course.NotFound", $"Course with ID '{id}' was not found."));
        }

        return Result.Success(CourseMapper.ToAdminDto(course));
    }

    public async Task<Result<AdminCourseDto>> CreateAsync(
        string slug,
        bool isPublished,
        int? displayOrder,
        IReadOnlyList<CourseTranslationDto> translations,
        CancellationToken cancellationToken = default)
    {
        var normalizedSlug = slug.Trim().ToLowerInvariant();
        var slugExists = await _dbContext.Courses.AnyAsync(c => c.Slug == normalizedSlug, cancellationToken);
        if (slugExists)
        {
            return Result.Failure<AdminCourseDto>(
                Error.Conflict("Course.SlugConflict", $"A course with slug '{slug}' already exists."));
        }

        var arTrans = translations.FirstOrDefault(t => string.Equals(t.LanguageCode, "ar", StringComparison.OrdinalIgnoreCase));
        if (arTrans is null || string.IsNullOrWhiteSpace(arTrans.Title))
        {
            return Result.Failure<AdminCourseDto>(
                Error.Validation("Course.ArabicRequired", "Arabic translation ('ar') is required with a non-empty title."));
        }

        var enTrans = translations.FirstOrDefault(t => string.Equals(t.LanguageCode, "en", StringComparison.OrdinalIgnoreCase));
        var enTitle = !string.IsNullOrWhiteSpace(enTrans?.Title) ? enTrans.Title.Trim() : arTrans.Title.Trim();
        var enDesc = !string.IsNullOrWhiteSpace(enTrans?.Description) ? enTrans.Description.Trim() : arTrans.Description.Trim();
        var enShortDesc = !string.IsNullOrWhiteSpace(enTrans?.ShortDescription) ? enTrans.ShortDescription.Trim() : arTrans.ShortDescription?.Trim();
        var enWhatYouLearn = !string.IsNullOrWhiteSpace(enTrans?.WhatYouLearn) ? enTrans.WhatYouLearn.Trim() : arTrans.WhatYouLearn?.Trim();

        int order;
        if (displayOrder.HasValue && displayOrder.Value > 0)
        {
            order = displayOrder.Value;
        }
        else
        {
            order = await _displayOrderReorderer.GetNextOrderAsync(_dbContext.Courses, cancellationToken);
        }

        var course = new Course
        {
            Id = Guid.NewGuid(),
            Slug = normalizedSlug,
            DisplayOrder = order,
            IsPublished = isPublished,
            CreatedAt = _dateTimeProvider.UtcNow,
            Translations =
            [
                new()
                {
                    Id = Guid.NewGuid(),
                    LanguageCode = "ar",
                    Title = arTrans.Title.Trim(),
                    Description = arTrans.Description.Trim(),
                    ShortDescription = arTrans.ShortDescription?.Trim(),
                    WhatYouLearn = arTrans.WhatYouLearn?.Trim()
                },
                new()
                {
                    Id = Guid.NewGuid(),
                    LanguageCode = "en",
                    Title = enTitle,
                    Description = enDesc,
                    ShortDescription = enShortDesc,
                    WhatYouLearn = enWhatYouLearn
                }
            ]
        };

        _dbContext.Courses.Add(course);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Created new course {Id} with slug {Slug}", course.Id, course.Slug);
        return Result.Success(CourseMapper.ToAdminDto(course));
    }

    public async Task<Result<AdminCourseDto>> UpdateAsync(
        Guid id,
        string slug,
        bool isPublished,
        int displayOrder,
        IReadOnlyList<CourseTranslationDto> translations,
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

        var normalizedSlug = slug.Trim().ToLowerInvariant();
        var slugExists = await _dbContext.Courses.AnyAsync(c => c.Slug == normalizedSlug && c.Id != id, cancellationToken);
        if (slugExists)
        {
            return Result.Failure<AdminCourseDto>(
                Error.Conflict("Course.SlugConflict", $"A course with slug '{slug}' already exists."));
        }

        var arTrans = translations.FirstOrDefault(t => string.Equals(t.LanguageCode, "ar", StringComparison.OrdinalIgnoreCase));
        if (arTrans is null || string.IsNullOrWhiteSpace(arTrans.Title))
        {
            return Result.Failure<AdminCourseDto>(
                Error.Validation("Course.ArabicRequired", "Arabic translation ('ar') is required with a non-empty title."));
        }

        var enTrans = translations.FirstOrDefault(t => string.Equals(t.LanguageCode, "en", StringComparison.OrdinalIgnoreCase));
        var enTitle = !string.IsNullOrWhiteSpace(enTrans?.Title) ? enTrans.Title.Trim() : arTrans.Title.Trim();
        var enDesc = !string.IsNullOrWhiteSpace(enTrans?.Description) ? enTrans.Description.Trim() : arTrans.Description.Trim();
        var enShortDesc = !string.IsNullOrWhiteSpace(enTrans?.ShortDescription) ? enTrans.ShortDescription.Trim() : arTrans.ShortDescription?.Trim();
        var enWhatYouLearn = !string.IsNullOrWhiteSpace(enTrans?.WhatYouLearn) ? enTrans.WhatYouLearn.Trim() : arTrans.WhatYouLearn?.Trim();

        course.Slug = normalizedSlug;
        course.DisplayOrder = displayOrder;
        course.IsPublished = isPublished;
        course.UpdatedAt = _dateTimeProvider.UtcNow;

        // Upsert Arabic translation
        var existingAr = course.Translations.FirstOrDefault(t => string.Equals(t.LanguageCode, "ar", StringComparison.OrdinalIgnoreCase));
        if (existingAr is not null)
        {
            existingAr.Title = arTrans.Title.Trim();
            existingAr.Description = arTrans.Description.Trim();
            existingAr.ShortDescription = arTrans.ShortDescription?.Trim();
            existingAr.WhatYouLearn = arTrans.WhatYouLearn?.Trim();
        }
        else
        {
            course.Translations.Add(new CourseTranslation
            {
                Id = Guid.NewGuid(),
                LanguageCode = "ar",
                Title = arTrans.Title.Trim(),
                Description = arTrans.Description.Trim(),
                ShortDescription = arTrans.ShortDescription?.Trim(),
                WhatYouLearn = arTrans.WhatYouLearn?.Trim()
            });
        }

        // Upsert English translation
        var existingEn = course.Translations.FirstOrDefault(t => string.Equals(t.LanguageCode, "en", StringComparison.OrdinalIgnoreCase));
        if (existingEn is not null)
        {
            existingEn.Title = enTitle;
            existingEn.Description = enDesc;
            existingEn.ShortDescription = enShortDesc;
            existingEn.WhatYouLearn = enWhatYouLearn;
        }
        else
        {
            course.Translations.Add(new CourseTranslation
            {
                Id = Guid.NewGuid(),
                LanguageCode = "en",
                Title = enTitle,
                Description = enDesc,
                ShortDescription = enShortDesc,
                WhatYouLearn = enWhatYouLearn
            });
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Updated course {Id}", course.Id);

        return Result.Success(CourseMapper.ToAdminDto(course));
    }

    public async Task<Result> DeleteAsync(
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

        _dbContext.Courses.Remove(course);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Soft-deleted course {Id}", id);
        return Result.Success();
    }
}


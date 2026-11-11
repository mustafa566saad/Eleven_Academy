using Eleven.Application.Cohorts.DTOs;
using Eleven.Application.Cohorts.Mappers;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Catalog;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Eleven.Infrastructure.Catalog;

public class CohortService : ICohortService
{
    private readonly ElevenDbContext _dbContext;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly ILogger<CohortService> _logger;

    public CohortService(
        ElevenDbContext dbContext,
        IDateTimeProvider dateTimeProvider,
        ILogger<CohortService> logger)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _dateTimeProvider = dateTimeProvider ?? throw new ArgumentNullException(nameof(dateTimeProvider));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<Result<PagedResult<CohortDto>>> GetAdminCohortsAsync(
        Guid? courseId,
        CohortStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _dbContext.Cohorts
            .AsNoTracking();

        if (courseId.HasValue)
        {
            query = query.Where(c => c.CourseId == courseId.Value);
        }

        if (status.HasValue)
        {
            query = query.Where(c => c.Status == status.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(c => c.StartDate)
            .ThenBy(c => c.Code)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var dtos = items.Select(CohortMapper.ToDto).ToList();
        return Result.Success(new PagedResult<CohortDto>(dtos, totalCount, page, pageSize));
    }

    public async Task<Result<CohortDto>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var cohort = await _dbContext.Cohorts
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

        if (cohort is null)
        {
            return Result.Failure<CohortDto>(
                Error.NotFound("Cohort.NotFound", $"Cohort with ID '{id}' was not found."));
        }

        return Result.Success(CohortMapper.ToDto(cohort));
    }

    public async Task<Result<CohortDto>> CreateAsync(
        Guid courseId,
        string code,
        DateOnly startDate,
        DateOnly endDate,
        int? capacity,
        CohortStatus status,
        string? location,
        string? notes,
        CancellationToken cancellationToken = default)
    {
        var courseExists = await _dbContext.Courses.AnyAsync(c => c.Id == courseId, cancellationToken);
        if (!courseExists)
        {
            return Result.Failure<CohortDto>(
                Error.NotFound("Course.NotFound", $"Course with ID '{courseId}' was not found."));
        }

        if (endDate <= startDate)
        {
            return Result.Failure<CohortDto>(
                Error.Validation("Cohort.InvalidDates", "End date must be greater than start date."));
        }

        if (capacity.HasValue && capacity.Value < 1)
        {
            return Result.Failure<CohortDto>(
                Error.Validation("Cohort.InvalidCapacity", "Capacity must be at least 1."));
        }

        var trimmedCode = code.Trim();
        var codeExists = await _dbContext.Cohorts
            .AnyAsync(c => c.CourseId == courseId && c.Code == trimmedCode, cancellationToken);
        if (codeExists)
        {
            return Result.Failure<CohortDto>(
                Error.Conflict("Cohort.CodeConflict", $"A cohort with code '{trimmedCode}' already exists for this course."));
        }

        var cohort = new Cohort
        {
            Id = Guid.NewGuid(),
            CourseId = courseId,
            Code = trimmedCode,
            StartDate = startDate,
            EndDate = endDate,
            Capacity = capacity,
            Status = status,
            Location = location?.Trim(),
            Notes = notes?.Trim(),
            CreatedAt = _dateTimeProvider.UtcNow
        };

        _dbContext.Cohorts.Add(cohort);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Created new cohort {Id} with code {Code} for course {CourseId}", cohort.Id, cohort.Code, cohort.CourseId);
        return Result.Success(CohortMapper.ToDto(cohort));
    }

    public async Task<Result<CohortDto>> UpdateAsync(
        Guid id,
        Guid courseId,
        string code,
        DateOnly startDate,
        DateOnly endDate,
        int? capacity,
        CohortStatus status,
        string? location,
        string? notes,
        CancellationToken cancellationToken = default)
    {
        var cohort = await _dbContext.Cohorts
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

        if (cohort is null)
        {
            return Result.Failure<CohortDto>(
                Error.NotFound("Cohort.NotFound", $"Cohort with ID '{id}' was not found."));
        }

        var courseExists = await _dbContext.Courses.AnyAsync(c => c.Id == courseId, cancellationToken);
        if (!courseExists)
        {
            return Result.Failure<CohortDto>(
                Error.NotFound("Course.NotFound", $"Course with ID '{courseId}' was not found."));
        }

        if (endDate <= startDate)
        {
            return Result.Failure<CohortDto>(
                Error.Validation("Cohort.InvalidDates", "End date must be greater than start date."));
        }

        if (!CohortCapacityRules.IsValidCapacity(capacity, cohort.EnrolledCount))
        {
            if (capacity.HasValue && capacity.Value < 1)
            {
                return Result.Failure<CohortDto>(
                    Error.Validation("Cohort.InvalidCapacity", "Capacity must be at least 1."));
            }

            return Result.Failure<CohortDto>(
                Error.Validation(
                    "Cohort.CapacityBelowEnrolled",
                    $"Capacity ({capacity}) cannot be less than the current enrolled count ({cohort.EnrolledCount})."));
        }

        var trimmedCode = code.Trim();
        var codeExists = await _dbContext.Cohorts
            .AnyAsync(c => c.CourseId == courseId && c.Code == trimmedCode && c.Id != id, cancellationToken);
        if (codeExists)
        {
            return Result.Failure<CohortDto>(
                Error.Conflict("Cohort.CodeConflict", $"A cohort with code '{trimmedCode}' already exists for this course."));
        }

        cohort.CourseId = courseId;
        cohort.Code = trimmedCode;
        cohort.StartDate = startDate;
        cohort.EndDate = endDate;
        cohort.Capacity = capacity;
        cohort.Status = status;
        cohort.Location = location?.Trim();
        cohort.Notes = notes?.Trim();
        cohort.UpdatedAt = _dateTimeProvider.UtcNow;

        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Updated cohort {Id} ({Code})", cohort.Id, cohort.Code);
        return Result.Success(CohortMapper.ToDto(cohort));
    }

    public async Task<Result> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var cohort = await _dbContext.Cohorts
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

        if (cohort is null)
        {
            return Result.Failure(
                Error.NotFound("Cohort.NotFound", $"Cohort with ID '{id}' was not found."));
        }

        cohort.IsDeleted = true;
        cohort.DeletedAt = _dateTimeProvider.UtcNow;

        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Soft-deleted cohort {Id} ({Code})", cohort.Id, cohort.Code);
        return Result.Success();
    }
}

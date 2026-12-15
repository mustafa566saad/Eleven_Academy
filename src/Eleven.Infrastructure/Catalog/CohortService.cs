using Eleven.Infrastructure.Catalog.Admissions;
using Eleven.Domain.Admissions;
using Eleven.Application.Cohorts.DTOs;
using Eleven.Application.Cohorts.Mappers;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Catalog;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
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
    private readonly ICurrentUserService _currentUserService;
    private readonly IInstructorOwnershipService _ownershipService;

    public CohortService(
        ElevenDbContext dbContext,
        IDateTimeProvider dateTimeProvider,
        ILogger<CohortService> logger,
        ICurrentUserService currentUserService,
        IInstructorOwnershipService ownershipService)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _dateTimeProvider = dateTimeProvider ?? throw new ArgumentNullException(nameof(dateTimeProvider));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
        _ownershipService = ownershipService ?? throw new ArgumentNullException(nameof(ownershipService));
    }

    private IQueryable<RequestSeat> Holds()
    {
        var now = _dateTimeProvider.UtcNowOffset;
        return _dbContext.RequestSeats.Where(s => s.Request.Status == EnrollmentRequestStatus.Approved && s.Request.Deadline > now);
    }

    private bool HasGlobalCohortAccess() =>
        !_currentUserService.IsAuthenticated
        || _currentUserService.HasPermission(Permissions.CohortsAccessAny)
        || _currentUserService.Roles.Contains(Roles.Admin, StringComparer.OrdinalIgnoreCase)
        || _currentUserService.Roles.Contains(Roles.SuperAdmin, StringComparer.OrdinalIgnoreCase);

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

        if (!HasGlobalCohortAccess())
        {
            var userId = _currentUserService.UserId;
            if (!userId.HasValue)
            {
                return Result.Success(PagedResult<CohortDto>.Empty(page, pageSize));
            }

            query = query.Where(c => _dbContext.CourseInstructors.Any(ci =>
                ci.CourseId == c.CourseId
                && ci.Instructor != null
                && ci.Instructor.UserId == userId.Value
                && ci.Instructor.IsActive
                && !ci.Instructor.IsDeleted));
        }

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

        var ids = items.Select(x => x.Id).ToArray();
        var holds = await Holds().Where(x => ids.Contains(x.CohortId)).GroupBy(x => x.CohortId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);
        var dtos = items.Select(x => CohortMapper.ToDto(x, holds.GetValueOrDefault(x.Id))).ToList();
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

        if (!HasGlobalCohortAccess())
        {
            var ownership = await _ownershipService.EnsureCanManageCohortAsync(id, cancellationToken);
            if (!ownership.IsSuccess)
            {
                return Result.Failure<CohortDto>(ownership.Error);
            }
        }

        return Result.Success(CohortMapper.ToDto(cohort, await Holds().CountAsync(x => x.CohortId == cohort.Id, cancellationToken)));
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
        return Result.Success(CohortMapper.ToDto(cohort, await Holds().CountAsync(x => x.CohortId == cohort.Id, cancellationToken)));
    }

    public Task<Result<CohortDto>> UpdateAsync(
        Guid id,
        Guid courseId,
        string code,
        DateOnly startDate,
        DateOnly endDate,
        int? capacity,
        CohortStatus status,
        string? location,
        string? notes,
        CancellationToken cancellationToken = default) => _dbContext.WriteAsync<CohortDto>(async () =>
    {
        var cohort = await _dbContext.Cohorts
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

        if (cohort is null)
        {
            return Result.Failure<CohortDto>(
                Error.NotFound("Cohort.NotFound", $"Cohort with ID '{id}' was not found."));
        }

        if (!HasGlobalCohortAccess())
        {
            var ownership = await _ownershipService.EnsureCanManageCohortAsync(id, cancellationToken);
            if (!ownership.IsSuccess)
            {
                return Result.Failure<CohortDto>(ownership.Error);
            }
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

        var reserved = await Holds().CountAsync(x => x.CohortId == id, cancellationToken);
        if ((reserved > 0 && (capacity < cohort.EnrolledCount + reserved || status != CohortStatus.Open)) ||
            (courseId != cohort.CourseId && (cohort.EnrolledCount > 0 || await _dbContext.RequestSeats.AnyAsync(x => x.CohortId == id && x.Open, cancellationToken))))
            return Error.Conflict("Admission.Occupied", "");
        if (cohort.Capacity.HasValue && cohort.Capacity <= cohort.EnrolledCount + reserved &&
            (!capacity.HasValue || capacity > cohort.Capacity))
            await AdmissionNotifications.Waiting(_dbContext, [id], _dateTimeProvider.UtcNowOffset, cancellationToken);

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
        return Result.Success(CohortMapper.ToDto(cohort, await Holds().CountAsync(x => x.CohortId == cohort.Id, cancellationToken)));
    }, cancellationToken);

    public async Task<Result> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default) => await _dbContext.WriteAsync<bool>(async () =>
    {
        var cohort = await _dbContext.Cohorts
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

        if (cohort is null)
        {
            return Result.Failure<bool>(
                Error.NotFound("Cohort.NotFound", $"Cohort with ID '{id}' was not found."));
        }

        if (cohort.EnrolledCount > 0 || await _dbContext.RequestSeats.AnyAsync(x => x.CohortId == id && x.Open, cancellationToken))
            return Error.Conflict("Admission.Occupied", "");
        cohort.IsDeleted = true;
        cohort.DeletedAt = _dateTimeProvider.UtcNow;

        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Soft-deleted cohort {Id} ({Code})", cohort.Id, cohort.Code);
        return true;
    }, cancellationToken);
}

using Eleven.Application.Common.Interfaces;
using Eleven.Application.Evaluations.DTOs;
using Eleven.Application.Evaluations.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Domain.Evaluations;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Evaluations;

public sealed class AdminRubricService(
    ElevenDbContext dbContext,
    IEnumerable<IDeletionGuard<EvaluationRubric>> deletionGuards,
    IDateTimeProvider dateTimeProvider) : IAdminRubricService
{
    public async Task<Result<IReadOnlyList<RubricResponse>>> GetByCourseAsync(
        Guid courseId,
        bool? isActive = null,
        CancellationToken ct = default)
    {
        var courseExists = await dbContext.Courses
            .AsNoTracking()
            .AnyAsync(c => c.Id == courseId, ct);

        if (!courseExists)
        {
            return Result.Failure<IReadOnlyList<RubricResponse>>(
                Error.NotFound("Course.NotFound", $"Course '{courseId}' was not found."));
        }

        var query = dbContext.EvaluationRubrics
            .AsNoTracking()
            .Where(r => r.CourseId == courseId);

        if (isActive.HasValue)
        {
            query = query.Where(r => r.IsActive == isActive.Value);
        }

        var items = await query
            .OrderByDescending(r => r.CreatedAt)
            .ThenBy(r => r.Id)
            .Select(r => new RubricResponse(
                r.Id,
                r.CourseId,
                r.Name,
                r.Description,
                r.IsActive,
                r.Criteria.Count,
                r.CreatedAt,
                r.UpdatedAt))
            .ToListAsync(ct);

        return Result.Success<IReadOnlyList<RubricResponse>>(items);
    }

    public async Task<Result<RubricResponse>> GetByIdAsync(
        Guid id,
        CancellationToken ct = default)
    {
        var rubric = await dbContext.EvaluationRubrics
            .AsNoTracking()
            .Where(r => r.Id == id)
            .Select(r => new RubricResponse(
                r.Id,
                r.CourseId,
                r.Name,
                r.Description,
                r.IsActive,
                r.Criteria.Count,
                r.CreatedAt,
                r.UpdatedAt))
            .FirstOrDefaultAsync(ct);

        if (rubric is null)
        {
            return Result.Failure<RubricResponse>(
                Error.NotFound(EvaluationErrors.RubricNotFound, $"Rubric '{id}' was not found."));
        }

        return Result.Success(rubric);
    }

    public async Task<Result<RubricResponse>> CreateAsync(
        Guid courseId,
        CreateRubricRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var courseExists = await dbContext.Courses
            .AsNoTracking()
            .AnyAsync(c => c.Id == courseId, ct);

        if (!courseExists)
        {
            return Result.Failure<RubricResponse>(
                Error.NotFound("Course.NotFound", $"Course '{courseId}' was not found."));
        }

        var rubric = new EvaluationRubric
        {
            Id = Guid.NewGuid(),
            CourseId = courseId,
            Name = (request.Name ?? string.Empty).Trim(),
            Description = request.Description?.Trim(),
            IsActive = request.IsActive
        };

        dbContext.EvaluationRubrics.Add(rubric);
        await dbContext.SaveChangesAsync(ct);

        return Result.Success(new RubricResponse(
            rubric.Id,
            rubric.CourseId,
            rubric.Name,
            rubric.Description,
            rubric.IsActive,
            0,
            rubric.CreatedAt,
            rubric.UpdatedAt));
    }

    public async Task<Result<RubricResponse>> UpdateAsync(
        Guid id,
        UpdateRubricRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var rubric = await dbContext.EvaluationRubrics
            .FirstOrDefaultAsync(r => r.Id == id, ct);

        if (rubric is null)
        {
            return Result.Failure<RubricResponse>(
                Error.NotFound(EvaluationErrors.RubricNotFound, $"Rubric '{id}' was not found."));
        }

        rubric.Name = (request.Name ?? string.Empty).Trim();
        rubric.Description = request.Description?.Trim();
        rubric.IsActive = request.IsActive;

        await dbContext.SaveChangesAsync(ct);

        var criteriaCount = await dbContext.EvaluationCriteria
            .AsNoTracking()
            .CountAsync(c => c.RubricId == id, ct);

        return Result.Success(new RubricResponse(
            rubric.Id,
            rubric.CourseId,
            rubric.Name,
            rubric.Description,
            rubric.IsActive,
            criteriaCount,
            rubric.CreatedAt,
            rubric.UpdatedAt));
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var rubric = await dbContext.EvaluationRubrics
            .FirstOrDefaultAsync(r => r.Id == id, ct);

        if (rubric is null)
        {
            return Result.Failure(
                Error.NotFound(EvaluationErrors.RubricNotFound, $"Rubric '{id}' was not found."));
        }

        foreach (var guard in deletionGuards)
        {
            var canDelete = await guard.CanDeleteAsync(id, ct);
            if (!canDelete.IsSuccess)
            {
                return canDelete;
            }
        }

        rubric.IsDeleted = true;
        rubric.DeletedAt = dateTimeProvider.UtcNowOffset;

        await dbContext.SaveChangesAsync(ct);
        return Result.Success();
    }
}

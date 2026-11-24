using Eleven.Application.Common.Interfaces;
using Eleven.Application.Evaluations.DTOs;
using Eleven.Application.Evaluations.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Domain.Evaluations;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Evaluations;

public sealed class AdminCriterionService(
    ElevenDbContext dbContext,
    IDisplayOrderReorderer displayOrderReorderer,
    IEnumerable<IDeletionGuard<EvaluationCriterion>> deletionGuards,
    IDateTimeProvider dateTimeProvider) : IAdminCriterionService
{
    public async Task<Result<IReadOnlyList<CriterionResponse>>> GetByRubricAsync(
        Guid rubricId,
        CancellationToken ct = default)
    {
        var rubricExists = await dbContext.EvaluationRubrics
            .AsNoTracking()
            .AnyAsync(r => r.Id == rubricId, ct);

        if (!rubricExists)
        {
            return Result.Failure<IReadOnlyList<CriterionResponse>>(
                Error.NotFound(EvaluationErrors.RubricNotFound, $"Rubric '{rubricId}' was not found."));
        }

        var items = await dbContext.EvaluationCriteria
            .AsNoTracking()
            .Where(c => c.RubricId == rubricId)
            .OrderBy(c => c.DisplayOrder)
            .ThenBy(c => c.Id)
            .Select(c => new CriterionResponse(
                c.Id,
                c.RubricId,
                c.MaxScore,
                c.IsActive,
                c.DisplayOrder,
                dbContext.EvaluationScores.Any(s => s.CriterionId == c.Id && !s.Evaluation.IsDeleted),
                c.Translations
                    .OrderBy(t => t.LanguageCode)
                    .Select(t => new CriterionTranslationDto(t.LanguageCode, t.Name, t.Description))
                    .ToList(),
                c.CreatedAt,
                c.UpdatedAt))
            .ToListAsync(ct);

        return Result.Success<IReadOnlyList<CriterionResponse>>(items);
    }

    public async Task<Result<CriterionResponse>> GetByIdAsync(
        Guid id,
        CancellationToken ct = default)
    {
        var item = await dbContext.EvaluationCriteria
            .AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new CriterionResponse(
                c.Id,
                c.RubricId,
                c.MaxScore,
                c.IsActive,
                c.DisplayOrder,
                dbContext.EvaluationScores.Any(s => s.CriterionId == c.Id && !s.Evaluation.IsDeleted),
                c.Translations
                    .OrderBy(t => t.LanguageCode)
                    .Select(t => new CriterionTranslationDto(t.LanguageCode, t.Name, t.Description))
                    .ToList(),
                c.CreatedAt,
                c.UpdatedAt))
            .FirstOrDefaultAsync(ct);

        if (item is null)
        {
            return Result.Failure<CriterionResponse>(
                Error.NotFound(EvaluationErrors.CriterionNotFound, $"Criterion '{id}' was not found."));
        }

        return Result.Success(item);
    }

    public async Task<Result<CriterionResponse>> CreateAsync(
        Guid rubricId,
        CreateCriterionRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var rubricExists = await dbContext.EvaluationRubrics
            .AsNoTracking()
            .AnyAsync(r => r.Id == rubricId, ct);

        if (!rubricExists)
        {
            return Result.Failure<CriterionResponse>(
                Error.NotFound(EvaluationErrors.RubricNotFound, $"Rubric '{rubricId}' was not found."));
        }

        var nextOrder = await displayOrderReorderer.GetNextOrderAsync(
            dbContext.EvaluationCriteria.Where(c => c.RubricId == rubricId),
            ct);

        var criterionId = Guid.NewGuid();
        var translations = (request.Translations ?? [])
            .Select(t => new EvaluationCriterionTranslation
            {
                Id = Guid.NewGuid(),
                CriterionId = criterionId,
                LanguageCode = t.LanguageCode.Trim().ToLowerInvariant(),
                Name = t.Name.Trim(),
                Description = t.Description?.Trim()
            })
            .ToList();

        var criterion = new EvaluationCriterion
        {
            Id = criterionId,
            RubricId = rubricId,
            MaxScore = request.MaxScore,
            IsActive = request.IsActive,
            DisplayOrder = nextOrder,
            Translations = translations
        };

        dbContext.EvaluationCriteria.Add(criterion);
        await dbContext.SaveChangesAsync(ct);

        return Result.Success(new CriterionResponse(
            criterion.Id,
            criterion.RubricId,
            criterion.MaxScore,
            criterion.IsActive,
            criterion.DisplayOrder,
            false,
            criterion.Translations
                .OrderBy(t => t.LanguageCode)
                .Select(t => new CriterionTranslationDto(t.LanguageCode, t.Name, t.Description))
                .ToList(),
            criterion.CreatedAt,
            criterion.UpdatedAt));
    }

    public async Task<Result<CriterionResponse>> UpdateAsync(
        Guid id,
        UpdateCriterionRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var criterion = await dbContext.EvaluationCriteria
            .Include(c => c.Translations)
            .FirstOrDefaultAsync(c => c.Id == id, ct);

        if (criterion is null)
        {
            return Result.Failure<CriterionResponse>(
                Error.NotFound(EvaluationErrors.CriterionNotFound, $"Criterion '{id}' was not found."));
        }

        var hasScores = await dbContext.EvaluationScores
            .AsNoTracking()
            .AnyAsync(s => s.CriterionId == id && !s.Evaluation.IsDeleted, ct);

        if (hasScores && request.MaxScore != criterion.MaxScore)
        {
            return Result.Failure<CriterionResponse>(
                Error.Conflict(
                    EvaluationErrors.CriterionMaxScoreLocked,
                    "Criterion MaxScore cannot be changed after scores have been recorded."));
        }

        criterion.MaxScore = request.MaxScore;
        criterion.IsActive = request.IsActive;

        var incoming = (request.Translations ?? [])
            .Select(t => new
            {
                LanguageCode = t.LanguageCode.Trim().ToLowerInvariant(),
                Name = t.Name.Trim(),
                Description = t.Description?.Trim()
            })
            .ToList();

        var incomingCodes = incoming.Select(x => x.LanguageCode).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var toRemove = criterion.Translations
            .Where(t => !incomingCodes.Contains(t.LanguageCode))
            .ToList();

        foreach (var removed in toRemove)
        {
            dbContext.EvaluationCriterionTranslations.Remove(removed);
            criterion.Translations.Remove(removed);
        }

        foreach (var item in incoming)
        {
            var existing = criterion.Translations.FirstOrDefault(
                t => string.Equals(t.LanguageCode, item.LanguageCode, StringComparison.OrdinalIgnoreCase));

            if (existing is not null)
            {
                existing.Name = item.Name;
                existing.Description = item.Description;
            }
            else
            {
                var added = new EvaluationCriterionTranslation
                {
                    Id = Guid.NewGuid(),
                    CriterionId = criterion.Id,
                    LanguageCode = item.LanguageCode,
                    Name = item.Name,
                    Description = item.Description
                };
                dbContext.EvaluationCriterionTranslations.Add(added);
            }
        }

        await dbContext.SaveChangesAsync(ct);

        return Result.Success(new CriterionResponse(
            criterion.Id,
            criterion.RubricId,
            criterion.MaxScore,
            criterion.IsActive,
            criterion.DisplayOrder,
            hasScores,
            criterion.Translations
                .OrderBy(t => t.LanguageCode)
                .Select(t => new CriterionTranslationDto(t.LanguageCode, t.Name, t.Description))
                .ToList(),
            criterion.CreatedAt,
            criterion.UpdatedAt));
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var criterion = await dbContext.EvaluationCriteria
            .FirstOrDefaultAsync(c => c.Id == id, ct);

        if (criterion is null)
        {
            return Result.Failure(
                Error.NotFound(EvaluationErrors.CriterionNotFound, $"Criterion '{id}' was not found."));
        }

        foreach (var guard in deletionGuards)
        {
            var canDelete = await guard.CanDeleteAsync(id, ct);
            if (!canDelete.IsSuccess)
            {
                return canDelete;
            }
        }

        criterion.IsDeleted = true;
        criterion.DeletedAt = dateTimeProvider.UtcNowOffset;

        await dbContext.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<CriterionResponse>>> ReorderAsync(
        Guid rubricId,
        ReorderCriteriaRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var rubricExists = await dbContext.EvaluationRubrics
            .AsNoTracking()
            .AnyAsync(r => r.Id == rubricId, ct);

        if (!rubricExists)
        {
            return Result.Failure<IReadOnlyList<CriterionResponse>>(
                Error.NotFound(EvaluationErrors.RubricNotFound, $"Rubric '{rubricId}' was not found."));
        }

        var reorderResult = await displayOrderReorderer.ReorderAsync(
            dbContext.EvaluationCriteria.Where(c => c.RubricId == rubricId),
            request.OrderedIds ?? [],
            ct);

        if (!reorderResult.IsSuccess)
        {
            return Result.Failure<IReadOnlyList<CriterionResponse>>(reorderResult.Error);
        }

        return await GetByRubricAsync(rubricId, ct);
    }
}

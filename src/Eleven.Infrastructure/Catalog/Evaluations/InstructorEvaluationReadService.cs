using Eleven.Application.Common.Interfaces;
using Eleven.Application.Evaluations.DTOs;
using Eleven.Application.Evaluations.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Evaluations;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Evaluations;

public sealed class InstructorEvaluationReadService(
    ElevenDbContext dbContext,
    IInstructorOwnershipService ownershipService,
    ILanguageContext languageContext) : IInstructorEvaluationReadService
{
    public async Task<Result<PagedResult<InstructorEvaluationListItemDto>>> GetCohortEvaluationsAsync(
        Guid cohortId,
        InstructorEvaluationsQuery query,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var cohortExists = await dbContext.Cohorts
            .AsNoTracking()
            .AnyAsync(c => c.Id == cohortId, ct);

        if (!cohortExists)
        {
            return Result.Failure<PagedResult<InstructorEvaluationListItemDto>>(
                Error.NotFound("Cohort.NotFound", $"Cohort '{cohortId}' was not found."));
        }

        var authResult = await ownershipService.EnsureCanManageCohortAsync(cohortId, ct);
        if (!authResult.IsSuccess)
        {
            return Result.Failure<PagedResult<InstructorEvaluationListItemDto>>(authResult.Error);
        }

        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);
        var fromDate = query.From;
        var toDate = query.To;

        var evalsQuery = dbContext.Evaluations
            .AsNoTracking()
            .Where(e => e.CohortId == cohortId);

        if (query.StudentId.HasValue)
        {
            evalsQuery = evalsQuery.Where(e => e.StudentId == query.StudentId.Value);
        }

        if (query.RubricId.HasValue)
        {
            evalsQuery = evalsQuery.Where(e => e.RubricId == query.RubricId.Value);
        }

        if (query.IsVisible.HasValue)
        {
            evalsQuery = evalsQuery.Where(e => e.IsVisible == query.IsVisible.Value);
        }

        if (fromDate.HasValue)
        {
            evalsQuery = evalsQuery.Where(e => e.EvaluationDate >= fromDate.Value);
        }

        if (toDate.HasValue)
        {
            evalsQuery = evalsQuery.Where(e => e.EvaluationDate <= toDate.Value);
        }

        var totalCount = await evalsQuery.CountAsync(ct);

        var rawItems = await (
            from e in evalsQuery
            join u in dbContext.Users.AsNoTracking().IgnoreQueryFilters() on e.StudentId equals u.Id into users
            from u in users.DefaultIfEmpty()
            orderby e.EvaluationDate descending, e.CreatedAt descending, e.Id
            select new
            {
                e.Id,
                e.StudentId,
                StudentName = u != null ? (u.FirstName + " " + u.LastName).Trim() : string.Empty,
                e.RubricId,
                RubricName = e.Rubric.Name,
                e.EvaluationDate,
                e.IsVisible,
                e.PublishedAt,
                e.CreatedAt,
                ScorePairs = e.Scores.Select(s => new { s.Score, s.Criterion.MaxScore }).ToList()
            }
        )
        .Skip((page - 1) * pageSize)
        .Take(pageSize)
        .ToListAsync(ct);

        var items = rawItems
            .Select(x => new InstructorEvaluationListItemDto(
                x.Id,
                x.StudentId,
                x.StudentName,
                x.RubricId,
                x.RubricName,
                x.EvaluationDate,
                x.IsVisible,
                x.PublishedAt,
                EvaluationRules.ComputeOverallPercentage(
                    x.ScorePairs.Select(p => (p.Score, p.MaxScore)).ToList()),
                x.CreatedAt))
            .ToList();

        return Result.Success(new PagedResult<InstructorEvaluationListItemDto>(items, totalCount, page, pageSize));
    }

    public async Task<Result<EvaluationDetailResponse>> GetByIdAsync(
        Guid id,
        CancellationToken ct = default)
    {
        var lang = languageContext.Language;
        var languages = string.Equals(lang, SupportedLanguages.Arabic, StringComparison.OrdinalIgnoreCase)
            ? new[] { SupportedLanguages.Arabic }
            : new[] { lang, SupportedLanguages.Arabic };

        var eval = await (
            from e in dbContext.Evaluations.AsNoTracking()
            join u in dbContext.Users.AsNoTracking().IgnoreQueryFilters() on e.StudentId equals u.Id into users
            from u in users.DefaultIfEmpty()
            where e.Id == id
            select new
            {
                e.Id,
                e.CohortId,
                e.StudentId,
                StudentName = u != null ? (u.FirstName + " " + u.LastName).Trim() : string.Empty,
                e.RubricId,
                RubricName = e.Rubric.Name,
                e.EvaluatorUserId,
                e.EvaluationDate,
                e.Comments,
                e.IsVisible,
                e.PublishedAt,
                e.CreatedAt,
                e.UpdatedAt,
                e.RowVersion,
                Scores = e.Scores
                    .OrderBy(s => s.Criterion.DisplayOrder)
                    .ThenBy(s => s.CriterionId)
                    .Select(s => new
                    {
                        s.CriterionId,
                        s.Criterion.MaxScore,
                        s.Score,
                        s.Comment,
                        Translations = s.Criterion.Translations
                            .Where(t => languages.Contains(t.LanguageCode))
                            .Select(t => new TranslationCandidate(t.LanguageCode, t.Name))
                            .ToList()
                    })
                    .ToList()
            }
        ).FirstOrDefaultAsync(ct);

        if (eval is null)
        {
            return Result.Failure<EvaluationDetailResponse>(
                Error.NotFound(EvaluationErrors.EvaluationNotFound, $"Evaluation '{id}' was not found."));
        }

        var authResult = await ownershipService.EnsureCanManageCohortAsync(eval.CohortId, ct);
        if (!authResult.IsSuccess)
        {
            return Result.Failure<EvaluationDetailResponse>(authResult.Error);
        }

        var scoreResponses = eval.Scores
            .Select(s => new EvaluationScoreResponse(
                s.CriterionId,
                s.Translations.GetTranslation(lang)?.Name ?? string.Empty,
                s.MaxScore,
                s.Score,
                s.Comment))
            .ToList();

        var overallPercentage = EvaluationRules.ComputeOverallPercentage(
            scoreResponses.Select(s => (s.Score, s.MaxScore)).ToList());

        return Result.Success(new EvaluationDetailResponse(
            eval.Id,
            eval.CohortId,
            eval.StudentId,
            eval.StudentName,
            eval.RubricId,
            eval.RubricName,
            eval.EvaluatorUserId,
            eval.EvaluationDate,
            eval.Comments,
            eval.IsVisible,
            eval.PublishedAt,
            overallPercentage,
            scoreResponses,
            eval.CreatedAt,
            eval.UpdatedAt,
            Convert.ToBase64String(eval.RowVersion)));
    }

    private sealed record TranslationCandidate(string LanguageCode, string Name) : ITranslation;
}

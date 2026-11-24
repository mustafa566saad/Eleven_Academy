using Eleven.Application.Common.Interfaces;
using Eleven.Application.Evaluations.DTOs;
using Eleven.Application.Evaluations.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Evaluations;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Evaluations;

public sealed class StudentEvaluationQueryService(
    ElevenDbContext dbContext,
    ICurrentUserService currentUserService,
    ILanguageContext languageContext) : IStudentEvaluationQueryService
{
    public async Task<Result<PagedResult<StudentEvaluationListItemDto>>> GetMyEvaluationsAsync(
        StudentEvaluationsQuery query,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var callerId = currentUserService.UserId;
        if (!callerId.HasValue)
        {
            return Result.Failure<PagedResult<StudentEvaluationListItemDto>>(
                Error.Unauthorized("Auth.Unauthorized", "User is not authenticated."));
        }

        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);
        var fromDate = query.From;
        var toDate = query.To;

        var lang = languageContext.Language;
        var languages = string.Equals(lang, SupportedLanguages.Arabic, StringComparison.OrdinalIgnoreCase)
            ? new[] { SupportedLanguages.Arabic }
            : new[] { lang, SupportedLanguages.Arabic };

        var baseQuery = dbContext.Evaluations
            .AsNoTracking()
            .Where(e => e.StudentId == callerId.Value && e.IsVisible);

        if (query.CohortId.HasValue)
        {
            baseQuery = baseQuery.Where(e => e.CohortId == query.CohortId.Value);
        }

        if (fromDate.HasValue)
        {
            baseQuery = baseQuery.Where(e => e.EvaluationDate >= fromDate.Value);
        }

        if (toDate.HasValue)
        {
            baseQuery = baseQuery.Where(e => e.EvaluationDate <= toDate.Value);
        }

        var totalCount = await baseQuery.CountAsync(ct);

        var rawItems = await baseQuery
            .OrderByDescending(e => e.EvaluationDate)
            .ThenByDescending(e => e.CreatedAt)
            .ThenBy(e => e.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(e => new
            {
                e.Id,
                e.CohortId,
                CohortCode = e.Cohort.Code,
                CourseTranslations = e.Cohort.Course != null
                    ? e.Cohort.Course.Translations
                        .Where(t => languages.Contains(t.LanguageCode))
                        .Select(t => new TranslationCandidate(t.LanguageCode, t.Title))
                        .ToList()
                    : new List<TranslationCandidate>(),
                RubricName = e.Rubric.Name,
                e.EvaluationDate,
                e.PublishedAt,
                e.Comments,
                ScorePairs = e.Scores.Select(s => new { s.Score, s.Criterion.MaxScore }).ToList()
            })
            .ToListAsync(ct);

        var items = rawItems
            .Select(x => new StudentEvaluationListItemDto(
                x.Id,
                x.CohortId,
                x.CohortCode,
                x.CourseTranslations.GetTranslation(lang)?.Value ?? string.Empty,
                x.RubricName,
                x.EvaluationDate,
                x.PublishedAt,
                EvaluationRules.ComputeOverallPercentage(
                    x.ScorePairs.Select(p => (p.Score, p.MaxScore)).ToList()),
                x.Comments))
            .ToList();

        return Result.Success(new PagedResult<StudentEvaluationListItemDto>(items, totalCount, page, pageSize));
    }

    public async Task<Result<StudentEvaluationDetailDto>> GetMyEvaluationByIdAsync(
        Guid id,
        CancellationToken ct = default)
    {
        var callerId = currentUserService.UserId;
        if (!callerId.HasValue)
        {
            return Result.Failure<StudentEvaluationDetailDto>(
                Error.Unauthorized("Auth.Unauthorized", "User is not authenticated."));
        }

        var lang = languageContext.Language;
        var languages = string.Equals(lang, SupportedLanguages.Arabic, StringComparison.OrdinalIgnoreCase)
            ? new[] { SupportedLanguages.Arabic }
            : new[] { lang, SupportedLanguages.Arabic };

        var eval = await dbContext.Evaluations
            .AsNoTracking()
            .Where(e => e.Id == id && e.StudentId == callerId.Value && e.IsVisible)
            .Select(e => new
            {
                e.Id,
                e.CohortId,
                CohortCode = e.Cohort.Code,
                CourseTranslations = e.Cohort.Course != null
                    ? e.Cohort.Course.Translations
                        .Where(t => languages.Contains(t.LanguageCode))
                        .Select(t => new TranslationCandidate(t.LanguageCode, t.Title))
                        .ToList()
                    : new List<TranslationCandidate>(),
                RubricName = e.Rubric.Name,
                e.EvaluatorUserId,
                e.EvaluationDate,
                e.Comments,
                e.PublishedAt,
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
            })
            .FirstOrDefaultAsync(ct);

        if (eval is null)
        {
            return Result.Failure<StudentEvaluationDetailDto>(
                Error.NotFound(EvaluationErrors.EvaluationNotFound, $"Evaluation '{id}' was not found."));
        }

        var evaluatorName = string.Empty;
        if (Guid.TryParse(eval.EvaluatorUserId, out var evaluatorGuid))
        {
            evaluatorName = await dbContext.Users
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(u => u.Id == evaluatorGuid)
                .Select(u => (u.FirstName + " " + u.LastName).Trim())
                .FirstOrDefaultAsync(ct) ?? string.Empty;
        }

        var scores = eval.Scores
            .Select(s => new StudentEvaluationScoreDto(
                s.CriterionId,
                s.Translations.GetTranslation(lang)?.Value ?? string.Empty,
                s.MaxScore,
                s.Score,
                s.Comment))
            .ToList();

        var overallPercentage = EvaluationRules.ComputeOverallPercentage(
            scores.Select(s => (s.Score, s.MaxScore)).ToList());

        return Result.Success(new StudentEvaluationDetailDto(
            eval.Id,
            eval.CohortId,
            eval.CohortCode,
            eval.CourseTranslations.GetTranslation(lang)?.Value ?? string.Empty,
            eval.RubricName,
            evaluatorName,
            eval.EvaluationDate,
            eval.Comments,
            eval.PublishedAt,
            overallPercentage,
            scores));
    }

    private sealed record TranslationCandidate(string LanguageCode, string Value) : ITranslation;
}

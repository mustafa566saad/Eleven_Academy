using Eleven.Application.Common.Interfaces;
using Eleven.Application.Evaluations.DTOs;
using Eleven.Application.Evaluations.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Evaluations;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Evaluations;

public sealed class StudentProgressQueryService(
    ElevenDbContext dbContext,
    ICurrentUserService currentUserService,
    ILanguageContext languageContext) : IStudentProgressQueryService
{
    public async Task<Result<EvaluationProgressResponse>> GetMyProgressAsync(
        EvaluationProgressQuery query,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var callerId = currentUserService.UserId;
        if (!callerId.HasValue)
        {
            return Result.Failure<EvaluationProgressResponse>(
                Error.Unauthorized("Auth.Unauthorized", "User is not authenticated."));
        }

        var lang = languageContext.Language;
        var languages = string.Equals(lang, SupportedLanguages.Arabic, StringComparison.OrdinalIgnoreCase)
            ? new[] { SupportedLanguages.Arabic }
            : new[] { lang, SupportedLanguages.Arabic };

        var fromDate = query.From;
        var toDate = query.To;

        var scoresQuery = dbContext.EvaluationScores
            .AsNoTracking()
            .Where(s => s.Evaluation.StudentId == callerId.Value &&
                        s.Evaluation.IsVisible &&
                        !s.Evaluation.IsDeleted);

        if (query.CohortId.HasValue)
        {
            scoresQuery = scoresQuery.Where(s => s.Evaluation.CohortId == query.CohortId.Value);
        }

        if (fromDate.HasValue)
        {
            scoresQuery = scoresQuery.Where(s => s.Evaluation.EvaluationDate >= fromDate.Value);
        }

        if (toDate.HasValue)
        {
            scoresQuery = scoresQuery.Where(s => s.Evaluation.EvaluationDate <= toDate.Value);
        }

        var rawRows = await scoresQuery
            .Select(s => new
            {
                s.CriterionId,
                s.Criterion.DisplayOrder,
                s.Criterion.MaxScore,
                s.Evaluation.EvaluationDate,
                s.Evaluation.CreatedAt,
                s.Score,
                Translations = s.Criterion.Translations
                    .Where(t => languages.Contains(t.LanguageCode))
                    .Select(t => new TranslationCandidate(t.LanguageCode, t.Name))
                    .ToList()
            })
            .ToListAsync(ct);

        var progressRows = rawRows
            .Select(r => new ProgressRow(
                r.CriterionId,
                r.Translations.GetTranslation(lang)?.Name ?? string.Empty,
                r.MaxScore,
                r.DisplayOrder,
                r.EvaluationDate,
                r.CreatedAt,
                r.Score))
            .ToList();

        var built = ProgressBuilder.Build(progressRows);

        var series = built
            .Select(s => new CriterionProgressDto(
                s.CriterionId,
                s.CriterionName,
                s.MaxScore,
                s.DataPoints.Select(dp => new ProgressPointDto(dp.Date, dp.Score)).ToList()))
            .ToList();

        return Result.Success(new EvaluationProgressResponse(series));
    }

    private sealed record TranslationCandidate(string LanguageCode, string Name) : ITranslation;
}

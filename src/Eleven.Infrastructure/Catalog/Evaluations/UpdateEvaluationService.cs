using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Application.Evaluations.DTOs;
using Eleven.Application.Evaluations.Interfaces;
using Eleven.Application.Notifications.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Entities;
using Eleven.Domain.Evaluations;
using Eleven.Domain.Notifications;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Catalog.Evaluations;

public sealed class UpdateEvaluationService(
    ElevenDbContext dbContext,
    IInstructorOwnershipService ownershipService,
    IDateTimeProvider dateTimeProvider,
    ICurrentUserService currentUserService,
    ILanguageContext languageContext,
    IOptions<AcademyOptions> academyOptions,
    Eleven.Application.Notifications.Interfaces.INotificationSender notificationSender) : IUpdateEvaluationService
{
    public async Task<Result<EvaluationDetailResponse>> UpdateAsync(
        Guid id,
        UpdateEvaluationRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        byte[] originalRowVersion;
        try
        {
            originalRowVersion = Convert.FromBase64String(request.RowVersion ?? string.Empty);
        }
        catch (FormatException)
        {
            return Result.Failure<EvaluationDetailResponse>(
                Error.Validation("Validation.Failed", "RowVersion: RowVersion must be a valid Base64 token."));
        }

        // 1. Load evaluation with Scores, Cohort, and Rubric
        var evaluation = await dbContext.Evaluations
            .Include(e => e.Scores)
            .Include(e => e.Cohort)
            .Include(e => e.Rubric)
            .FirstOrDefaultAsync(e => e.Id == id, ct);

        if (evaluation is null)
        {
            return Result.Failure<EvaluationDetailResponse>(
                Error.NotFound(EvaluationErrors.EvaluationNotFound, $"Evaluation '{id}' was not found."));
        }

        // 2. Ownership check
        var authResult = await ownershipService.EnsureCanManageCohortAsync(evaluation.CohortId, ct);
        if (!authResult.IsSuccess)
        {
            return Result.Failure<EvaluationDetailResponse>(authResult.Error);
        }

        // 3. Validate EvaluationDate
        var now = dateTimeProvider.UtcNowOffset;
        var today = AcademyDate.Today(now, academyOptions.Value.GetTimeZoneInfo());
        var dateResult = EvaluationRules.ValidateDate(request.EvaluationDate, evaluation.Cohort.StartDate, today);
        if (!dateResult.IsSuccess)
        {
            return Result.Failure<EvaluationDetailResponse>(
                Error.Conflict(EvaluationErrors.EvaluationInvalidDate, dateResult.Error.Description));
        }

        // 4. Load all rubric criteria (active + inactive) with translations for lang + ar
        var lang = languageContext.Language;
        var languages = string.Equals(lang, SupportedLanguages.Arabic, StringComparison.OrdinalIgnoreCase)
            ? new[] { SupportedLanguages.Arabic }
            : new[] { lang, SupportedLanguages.Arabic };

        var criteria = await dbContext.EvaluationCriteria
            .AsNoTracking()
            .Where(c => c.RubricId == evaluation.RubricId)
            .OrderBy(c => c.DisplayOrder)
            .ThenBy(c => c.Id)
            .Select(c => new
            {
                c.Id,
                c.MaxScore,
                c.IsActive,
                c.DisplayOrder,
                Translations = c.Translations
                    .Where(t => languages.Contains(t.LanguageCode))
                    .Select(t => new TranslationCandidate(t.LanguageCode, t.Name))
                    .ToList()
            })
            .ToListAsync(ct);

        var inactiveIds = criteria.Where(c => !c.IsActive).Select(c => c.Id).ToHashSet();
        var existingInactiveScoredIds = evaluation.Scores
            .Select(s => s.CriterionId)
            .Where(inactiveIds.Contains)
            .ToHashSet();

        var specs = criteria.Select(c => new CriterionSpec(c.Id, c.MaxScore, c.IsActive)).ToList();
        var submitted = (request.Scores ?? [])
            .Select(s => new ScoreInput(s.CriterionId, s.Score, s.Comment))
            .ToList();

        var scoreProblems = EvaluationRules.ValidateScores(
            specs,
            submitted,
            isUpdate: true,
            existingInactiveScoredIds);

        if (scoreProblems.Count > 0)
        {
            return Result.Failure<EvaluationDetailResponse>(
                Error.Validation(
                    "Validation.Failed",
                    string.Join("; ", scoreProblems.Select(p => $"{p.Field}: {p.Message}"))));
        }

        // 5. Merge scores: update existing, add new, keep omitted inactive scores untouched
        var existingByCriterion = evaluation.Scores.ToDictionary(s => s.CriterionId);
        foreach (var entry in submitted)
        {
            if (existingByCriterion.TryGetValue(entry.CriterionId, out var existing))
            {
                existing.Score = entry.Score;
                existing.Comment = entry.Comment;
            }
            else
            {
                var added = new EvaluationScore
                {
                    Id = Guid.NewGuid(),
                    EvaluationId = evaluation.Id,
                    CriterionId = entry.CriterionId,
                    Score = entry.Score,
                    Comment = entry.Comment
                };
                dbContext.EvaluationScores.Add(added);
            }
        }

        // 6. Apply visibility & concurrency token
        var vis = EvaluationRules.ApplyVisibility(
            evaluation.IsVisible,
            evaluation.PublishedAt,
            request.IsVisible,
            now);

        evaluation.EvaluationDate = request.EvaluationDate;
        evaluation.Comments = request.Comments;
        evaluation.IsVisible = vis.IsVisible;
        evaluation.PublishedAt = vis.PublishedAt;
        evaluation.UpdatedAt = now;
        evaluation.UpdatedBy = currentUserService.UserId?.ToString();

        dbContext.Entry(evaluation).Property(e => e.RowVersion).OriginalValue = originalRowVersion;

        try
        {
            await dbContext.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure<EvaluationDetailResponse>(
                Error.Conflict(
                    EvaluationErrors.EvaluationConcurrencyConflict,
                    "The evaluation was modified concurrently. Please reload and try again."));
        }

        if (vis.JustPublished)
        {
            var recipient = await dbContext.Users
                .AsNoTracking()
                .Where(u => u.Id == evaluation.StudentId && u.IsActive && !u.IsDeleted)
                .Select(u => new NotificationRecipient(u.Id, u.Email))
                .FirstOrDefaultAsync(ct);

            if (recipient is not null)
            {
                var content = NotificationMessageBuilder.ForEvaluationPublished(
                    evaluation.Rubric.Name,
                    evaluation.EvaluationDate);

                await notificationSender.SendAsync(
                    [recipient],
                    NotificationType.EvaluationPublished,
                    content,
                    relatedEntityId: evaluation.Id,
                    sendEmail: true,
                    ct);
            }
        }

        var studentName = await dbContext.Users
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(u => u.Id == evaluation.StudentId)
            .Select(u => (u.FirstName + " " + u.LastName).Trim())
            .FirstOrDefaultAsync(ct) ?? string.Empty;

        var criteriaById = criteria.ToDictionary(c => c.Id);
        var scoreResponses = evaluation.Scores
            .OrderBy(s => criteriaById.TryGetValue(s.CriterionId, out var c) ? c.DisplayOrder : int.MaxValue)
            .ThenBy(s => s.CriterionId)
            .Select(s =>
            {
                var crit = criteriaById[s.CriterionId];
                var name = crit.Translations.GetTranslation(lang)?.Name ?? string.Empty;
                return new EvaluationScoreResponse(
                    s.CriterionId,
                    name,
                    crit.MaxScore,
                    s.Score,
                    s.Comment);
            })
            .ToList();

        var overallPercentage = EvaluationRules.ComputeOverallPercentage(
            scoreResponses.Select(s => (s.Score, s.MaxScore)).ToList());

        return Result.Success(new EvaluationDetailResponse(
            evaluation.Id,
            evaluation.CohortId,
            evaluation.StudentId,
            studentName,
            evaluation.RubricId,
            evaluation.Rubric.Name,
            evaluation.EvaluatorUserId,
            evaluation.EvaluationDate,
            evaluation.Comments,
            evaluation.IsVisible,
            evaluation.PublishedAt,
            overallPercentage,
            scoreResponses,
            evaluation.CreatedAt,
            evaluation.UpdatedAt,
            Convert.ToBase64String(evaluation.RowVersion)));
    }

    private sealed record TranslationCandidate(string LanguageCode, string Name) : ITranslation;
}

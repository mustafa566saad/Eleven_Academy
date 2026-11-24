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

public sealed class CreateEvaluationService(
    ElevenDbContext dbContext,
    IInstructorOwnershipService ownershipService,
    IDateTimeProvider dateTimeProvider,
    ICurrentUserService currentUserService,
    ILanguageContext languageContext,
    IOptions<AcademyOptions> academyOptions,
    Eleven.Application.Notifications.Interfaces.INotificationSender notificationSender) : ICreateEvaluationService
{
    public async Task<Result<EvaluationDetailResponse>> CreateAsync(
        CreateEvaluationRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // 1. Cohort exists (404)
        var cohort = await dbContext.Cohorts
            .AsNoTracking()
            .Where(c => c.Id == request.CohortId)
            .Select(c => new { c.Id, c.CourseId, c.StartDate })
            .FirstOrDefaultAsync(ct);

        if (cohort is null)
        {
            return Result.Failure<EvaluationDetailResponse>(
                Error.NotFound("Cohort.NotFound", $"Cohort '{request.CohortId}' was not found."));
        }

        // 2. Ownership (403 Access.NotCohortInstructor)
        var authResult = await ownershipService.EnsureCanManageCohortAsync(cohort.Id, ct);
        if (!authResult.IsSuccess)
        {
            return Result.Failure<EvaluationDetailResponse>(authResult.Error);
        }

        // 3. Student has Active or Completed enrollment in cohort (409 Evaluation.StudentNotEligible)
        var enrollmentStatuses = await dbContext.Enrollments
            .AsNoTracking()
            .Where(e => e.CohortId == cohort.Id && e.StudentId == request.StudentId)
            .Select(e => e.Status)
            .ToListAsync(ct);

        if (!enrollmentStatuses.Any(EvaluationRules.CanEvaluateEnrollment))
        {
            return Result.Failure<EvaluationDetailResponse>(
                Error.Conflict(
                    EvaluationErrors.EvaluationStudentNotEligible,
                    "Student does not have an Active or Completed enrollment in this cohort."));
        }

        // 4. Rubric exists, belongs to cohort's course, and is active
        var rubric = await dbContext.EvaluationRubrics
            .AsNoTracking()
            .Where(r => r.Id == request.RubricId)
            .Select(r => new { r.Id, r.CourseId, r.Name, r.IsActive })
            .FirstOrDefaultAsync(ct);

        if (rubric is null)
        {
            return Result.Failure<EvaluationDetailResponse>(
                Error.NotFound(EvaluationErrors.RubricNotFound, $"Rubric '{request.RubricId}' was not found."));
        }

        if (rubric.CourseId != cohort.CourseId)
        {
            return Result.Failure<EvaluationDetailResponse>(
                Error.Conflict(
                    EvaluationErrors.RubricCourseMismatch,
                    "Rubric does not belong to the cohort's course."));
        }

        if (!rubric.IsActive)
        {
            return Result.Failure<EvaluationDetailResponse>(
                Error.Conflict(
                    EvaluationErrors.RubricInactive,
                    "Rubric is inactive."));
        }

        // 5. Load criteria with lang + ar translations; require at least 1 active criterion
        var lang = languageContext.Language;
        var languages = string.Equals(lang, SupportedLanguages.Arabic, StringComparison.OrdinalIgnoreCase)
            ? new[] { SupportedLanguages.Arabic }
            : new[] { lang, SupportedLanguages.Arabic };

        var criteria = await dbContext.EvaluationCriteria
            .AsNoTracking()
            .Where(c => c.RubricId == rubric.Id)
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

        if (!criteria.Any(c => c.IsActive))
        {
            return Result.Failure<EvaluationDetailResponse>(
                Error.Conflict(
                    EvaluationErrors.RubricNoActiveCriteria,
                    "Rubric has no active criteria."));
        }

        // 6. Validate EvaluationDate (<= today, >= cohort.StartDate)
        var now = dateTimeProvider.UtcNowOffset;
        var today = AcademyDate.Today(now, academyOptions.Value.GetTimeZoneInfo());
        var dateResult = EvaluationRules.ValidateDate(request.EvaluationDate, cohort.StartDate, today);
        if (!dateResult.IsSuccess)
        {
            return Result.Failure<EvaluationDetailResponse>(
                Error.Conflict(EvaluationErrors.EvaluationInvalidDate, dateResult.Error.Description));
        }

        // 7. Validate scores against criteria
        var specs = criteria.Select(c => new CriterionSpec(c.Id, c.MaxScore, c.IsActive)).ToList();
        var submitted = (request.Scores ?? [])
            .Select(s => new ScoreInput(s.CriterionId, s.Score, s.Comment))
            .ToList();

        var scoreProblems = EvaluationRules.ValidateScores(specs, submitted, isUpdate: false);
        if (scoreProblems.Count > 0)
        {
            return Result.Failure<EvaluationDetailResponse>(
                Error.Validation(
                    "Validation.Failed",
                    string.Join("; ", scoreProblems.Select(p => $"{p.Field}: {p.Message}"))));
        }

        // 8. Visibility & save
        var visibility = EvaluationRules.ApplyVisibility(false, null, request.IsVisible, now);
        var evaluatorId = currentUserService.UserId?.ToString() ?? "system";
        var evalId = Guid.NewGuid();

        var evaluation = new Evaluation
        {
            Id = evalId,
            CohortId = cohort.Id,
            StudentId = request.StudentId,
            RubricId = rubric.Id,
            EvaluatorUserId = evaluatorId,
            EvaluationDate = request.EvaluationDate,
            Comments = request.Comments,
            IsVisible = visibility.IsVisible,
            PublishedAt = visibility.PublishedAt,
            Scores = submitted.Select(s => new EvaluationScore
            {
                Id = Guid.NewGuid(),
                EvaluationId = evalId,
                CriterionId = s.CriterionId,
                Score = s.Score,
                Comment = s.Comment
            }).ToList()
        };

        dbContext.Evaluations.Add(evaluation);
        await dbContext.SaveChangesAsync(ct);

        if (visibility.JustPublished)
        {
            var recipient = await dbContext.Users
                .AsNoTracking()
                .Where(u => u.Id == evaluation.StudentId && u.IsActive && !u.IsDeleted)
                .Select(u => new NotificationRecipient(u.Id, u.Email))
                .FirstOrDefaultAsync(ct);

            if (recipient is not null)
            {
                var content = NotificationMessageBuilder.ForEvaluationPublished(
                    rubric.Name,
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
            .Where(u => u.Id == request.StudentId)
            .Select(u => (u.FirstName + " " + u.LastName).Trim())
            .FirstOrDefaultAsync(ct) ?? string.Empty;

        var criteriaById = criteria.ToDictionary(c => c.Id);
        var scoreResponses = evaluation.Scores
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
            rubric.Name,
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

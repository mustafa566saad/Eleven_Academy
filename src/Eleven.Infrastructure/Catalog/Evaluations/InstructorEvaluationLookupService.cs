using Eleven.Application.Common.Interfaces;
using Eleven.Application.Evaluations.DTOs;
using Eleven.Application.Evaluations.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Evaluations;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Evaluations;

public sealed class InstructorEvaluationLookupService(
    ElevenDbContext dbContext,
    IInstructorOwnershipService ownershipService,
    ILanguageContext languageContext) : IInstructorEvaluationLookupService
{
    private static readonly EnrollmentStatus[] EvaluableStatuses =
    [
        EnrollmentStatus.Active,
        EnrollmentStatus.Completed
    ];

    public async Task<Result<IReadOnlyList<CohortRubricLookupDto>>> GetCohortRubricsAsync(
        Guid cohortId,
        CancellationToken ct = default)
    {
        var cohort = await dbContext.Cohorts
            .AsNoTracking()
            .Where(c => c.Id == cohortId)
            .Select(c => new { c.Id, c.CourseId })
            .FirstOrDefaultAsync(ct);

        if (cohort is null)
        {
            return Result.Failure<IReadOnlyList<CohortRubricLookupDto>>(
                Error.NotFound("Cohort.NotFound", $"Cohort '{cohortId}' was not found."));
        }

        var authResult = await ownershipService.EnsureCanManageCohortAsync(cohortId, ct);
        if (!authResult.IsSuccess)
        {
            return Result.Failure<IReadOnlyList<CohortRubricLookupDto>>(authResult.Error);
        }

        var lang = languageContext.Language;
        var languages = string.Equals(lang, SupportedLanguages.Arabic, StringComparison.OrdinalIgnoreCase)
            ? new[] { SupportedLanguages.Arabic }
            : new[] { lang, SupportedLanguages.Arabic };

        var rawRubrics = await dbContext.EvaluationRubrics
            .AsNoTracking()
            .Where(r => r.CourseId == cohort.CourseId && r.IsActive)
            .OrderByDescending(r => r.CreatedAt)
            .ThenBy(r => r.Id)
            .Select(r => new
            {
                r.Id,
                r.Name,
                r.Description,
                Criteria = r.Criteria
                    .Where(c => c.IsActive)
                    .OrderBy(c => c.DisplayOrder)
                    .ThenBy(c => c.Id)
                    .Select(c => new
                    {
                        c.Id,
                        c.MaxScore,
                        c.DisplayOrder,
                        Translations = c.Translations
                            .Where(t => languages.Contains(t.LanguageCode))
                            .Select(t => new TranslationCandidate(t.LanguageCode, t.Name, t.Description))
                            .ToList()
                    })
                    .ToList()
            })
            .ToListAsync(ct);

        var result = rawRubrics
            .Select(r => new CohortRubricLookupDto(
                r.Id,
                r.Name,
                r.Description,
                r.Criteria.Select(c =>
                {
                    var tr = c.Translations.GetTranslation(lang);
                    return new CohortCriterionLookupDto(
                        c.Id,
                        tr?.Name ?? string.Empty,
                        tr?.Description,
                        c.MaxScore,
                        c.DisplayOrder);
                }).ToList()))
            .ToList();

        return Result.Success<IReadOnlyList<CohortRubricLookupDto>>(result);
    }

    public async Task<Result<IReadOnlyList<CohortEvaluableStudentDto>>> GetEvaluableStudentsAsync(
        Guid cohortId,
        CancellationToken ct = default)
    {
        var cohortExists = await dbContext.Cohorts
            .AsNoTracking()
            .AnyAsync(c => c.Id == cohortId, ct);

        if (!cohortExists)
        {
            return Result.Failure<IReadOnlyList<CohortEvaluableStudentDto>>(
                Error.NotFound("Cohort.NotFound", $"Cohort '{cohortId}' was not found."));
        }

        var authResult = await ownershipService.EnsureCanManageCohortAsync(cohortId, ct);
        if (!authResult.IsSuccess)
        {
            return Result.Failure<IReadOnlyList<CohortEvaluableStudentDto>>(authResult.Error);
        }

        var distinctStudents = dbContext.Enrollments
            .AsNoTracking()
            .Where(e => e.CohortId == cohortId && EvaluableStatuses.Contains(e.Status))
            .GroupBy(e => e.StudentId)
            .Select(g => new
            {
                StudentId = g.Key,
                Status = g.Min(x => x.Status)
            });

        var students = await (
            from e in distinctStudents
            join u in dbContext.Users.AsNoTracking().IgnoreQueryFilters() on e.StudentId equals u.Id
            let fullName = (u.FirstName + " " + u.LastName).Trim()
            orderby fullName, e.StudentId
            select new CohortEvaluableStudentDto(
                e.StudentId,
                fullName,
                e.Status)
        ).ToListAsync(ct);

        return Result.Success<IReadOnlyList<CohortEvaluableStudentDto>>(students);
    }

    private sealed record TranslationCandidate(
        string LanguageCode,
        string Name,
        string? Description) : ITranslation;
}

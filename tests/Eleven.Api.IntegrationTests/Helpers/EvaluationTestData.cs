using Eleven.Domain.Constants;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Entities;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Identity;
using Eleven.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Api.IntegrationTests.Helpers;

public static class EvaluationTestData
{
    public static async Task<(Course Course, Cohort Cohort, ApplicationUser InstructorUser, Instructor Instructor, PricingPlan Plan)>
        SeedCourseCohortInstructorAsync(
            ElevenDbContext db,
            DateOnly? cohortStartDate = null,
            CancellationToken ct = default)
    {
        var course = await CatalogTestData.SeedCourseAsync(
            db,
            slug: $"eval_c_{Guid.NewGuid():N}",
            isPublished: false);

        var start = cohortStartDate ?? new DateOnly(2026, 6, 1);
        var cohort = CatalogTestData.CreateCohort(
            course.Id,
            code: $"EVCOH_{Guid.NewGuid():N}",
            startDate: start,
            endDate: start.AddMonths(3));
        db.Cohorts.Add(cohort);

        var (instUser, instructor) = await PortalTestData.CreateInstructorUserAsync(db, ct: ct);

        db.CourseInstructors.Add(new CourseInstructor
        {
            CourseId = course.Id,
            InstructorId = instructor.Id,
            DisplayOrder = 1,
            IsPrimary = true
        });

        var plan = new PricingPlan
        {
            Id = Guid.NewGuid(),
            CourseId = course.Id,
            Type = PricingPlanType.Full,
            Price = 1000m,
            InstallmentsCount = 1,
            IsActive = true
        };
        db.PricingPlans.Add(plan);
        await db.SaveChangesAsync(ct);

        return (course, cohort, instUser, instructor, plan);
    }

    public static async Task<EvaluationRubric> SeedRubricAsync(
        ElevenDbContext db,
        Guid courseId,
        string? name = null,
        string? description = "Rubric description",
        bool isActive = true,
        CancellationToken ct = default)
    {
        var rubric = new EvaluationRubric
        {
            Id = Guid.NewGuid(),
            CourseId = courseId,
            Name = name ?? $"Rubric {Guid.NewGuid():N}",
            Description = description,
            IsActive = isActive,
            CreatedAt = DateTimeOffset.UtcNow
        };

        db.EvaluationRubrics.Add(rubric);
        await db.SaveChangesAsync(ct);
        return rubric;
    }

    public static async Task<EvaluationCriterion> SeedCriterionAsync(
        ElevenDbContext db,
        Guid rubricId,
        decimal maxScore = 10m,
        string? arName = null,
        string? enName = null,
        string? arDescription = null,
        string? enDescription = null,
        bool isActive = true,
        int displayOrder = 1,
        CancellationToken ct = default)
    {
        var criterionId = Guid.NewGuid();
        var criterion = new EvaluationCriterion
        {
            Id = criterionId,
            RubricId = rubricId,
            MaxScore = maxScore,
            IsActive = isActive,
            DisplayOrder = displayOrder,
            CreatedAt = DateTimeOffset.UtcNow,
            Translations =
            [
                new EvaluationCriterionTranslation
                {
                    Id = Guid.NewGuid(),
                    CriterionId = criterionId,
                    LanguageCode = SupportedLanguages.Arabic,
                    Name = arName ?? $"معيار {displayOrder}",
                    Description = arDescription
                }
            ]
        };

        if (enName is not null)
        {
            criterion.Translations.Add(new EvaluationCriterionTranslation
            {
                Id = Guid.NewGuid(),
                CriterionId = criterionId,
                LanguageCode = SupportedLanguages.English,
                Name = enName,
                Description = enDescription
            });
        }

        db.EvaluationCriteria.Add(criterion);
        await db.SaveChangesAsync(ct);
        return criterion;
    }

    public static async Task<(EvaluationRubric Rubric, List<EvaluationCriterion> Criteria)> SeedRubricWithCriteriaAsync(
        ElevenDbContext db,
        Guid courseId,
        int count = 2,
        decimal maxScore = 10m,
        bool isActive = true,
        CancellationToken ct = default)
    {
        var rubric = await SeedRubricAsync(db, courseId, isActive: isActive, ct: ct);
        var criteria = new List<EvaluationCriterion>(count);

        for (var i = 1; i <= count; i++)
        {
            criteria.Add(await SeedCriterionAsync(
                db,
                rubric.Id,
                maxScore: maxScore,
                arName: $"معيار {i}",
                enName: $"Criterion {i}",
                displayOrder: i,
                ct: ct));
        }

        return (rubric, criteria);
    }

    public static async Task<(ApplicationUser Student, Enrollment Enrollment)> SeedEnrolledStudentAsync(
        ElevenDbContext db,
        Guid cohortId,
        Guid? planId = null,
        EnrollmentStatus status = EnrollmentStatus.Active,
        string? firstName = null,
        string? lastName = null,
        CancellationToken ct = default)
    {
        var student = await EnrollmentTestData.SeedStudentUserAsync(
            db,
            $"eval_st_{Guid.NewGuid():N}@eleven.academy",
            ct);

        if (firstName is not null) student.FirstName = firstName;
        if (lastName is not null) student.LastName = lastName;

        var studentRole = await db.Roles.FirstOrDefaultAsync(r => r.Name == Roles.Student, ct);
        if (studentRole is not null)
        {
            var hasRole = await db.UserRoles.AnyAsync(
                ur => ur.UserId == student.Id && ur.RoleId == studentRole.Id,
                ct);
            if (!hasRole)
            {
                db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = student.Id, RoleId = studentRole.Id });
            }
        }

        await db.SaveChangesAsync(ct);

        if (planId is null)
        {
            var cohort = await db.Cohorts.FindAsync([cohortId], ct);
            var plan = new PricingPlan
            {
                Id = Guid.NewGuid(),
                CourseId = cohort!.CourseId,
                Type = PricingPlanType.Full,
                Price = 1000m,
                InstallmentsCount = 1,
                IsActive = true
            };
            db.PricingPlans.Add(plan);
            await db.SaveChangesAsync(ct);
            planId = plan.Id;
        }

        var enrollment = await EnrollmentTestData.SeedEnrollmentAsync(
            db,
            student.Id,
            cohortId,
            planId.Value,
            status,
            ct: ct);

        return (student, enrollment);
    }

    public static async Task<Evaluation> SeedEvaluationAsync(
        ElevenDbContext db,
        Guid cohortId,
        Guid studentId,
        Guid rubricId,
        string evaluatorUserId,
        DateOnly evaluationDate,
        IReadOnlyList<(Guid CriterionId, decimal Score, string? Comment)> scores,
        string? comments = null,
        bool isVisible = false,
        DateTimeOffset? publishedAt = null,
        DateTimeOffset? createdAt = null,
        CancellationToken ct = default)
    {
        var evalId = Guid.NewGuid();
        var now = createdAt ?? DateTimeOffset.UtcNow;
        var evaluation = new Evaluation
        {
            Id = evalId,
            CohortId = cohortId,
            StudentId = studentId,
            RubricId = rubricId,
            EvaluatorUserId = evaluatorUserId,
            EvaluationDate = evaluationDate,
            Comments = comments,
            IsVisible = isVisible,
            PublishedAt = publishedAt ?? (isVisible ? now : null),
            CreatedAt = now,
            CreatedBy = evaluatorUserId,
            Scores = scores.Select(s => new EvaluationScore
            {
                Id = Guid.NewGuid(),
                EvaluationId = evalId,
                CriterionId = s.CriterionId,
                Score = s.Score,
                Comment = s.Comment
            }).ToList()
        };

        db.Evaluations.Add(evaluation);
        await db.SaveChangesAsync(ct);
        return evaluation;
    }
}

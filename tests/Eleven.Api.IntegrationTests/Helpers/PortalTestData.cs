using Eleven.Domain.Assignments;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Identity;
using Eleven.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Api.IntegrationTests.Helpers;

public static class PortalTestData
{
    public static async Task<Material> SeedMaterialAsync(
        ElevenDbContext db,
        Guid cohortId,
        string title = "Test Material",
        string? description = "Material description",
        MaterialType type = MaterialType.Document,
        string? fileKey = null,
        string originalFileName = "test.pdf",
        long sizeBytes = 1024L,
        int displayOrder = 1,
        string? uploadedBy = "admin",
        CancellationToken ct = default)
    {
        var material = new Material
        {
            Id = Guid.NewGuid(),
            CohortId = cohortId,
            Title = title,
            Description = description,
            Type = type,
            FileKey = fileKey ?? $"materials/{Guid.NewGuid():N}.pdf",
            OriginalFileName = originalFileName,
            SizeBytes = sizeBytes,
            DisplayOrder = displayOrder,
            UploadedBy = uploadedBy,
            CreatedAt = DateTimeOffset.UtcNow
        };

        db.Materials.Add(material);
        await db.SaveChangesAsync(ct);
        return material;
    }

    public static async Task<Assignment> SeedAssignmentAsync(
        ElevenDbContext db,
        Guid cohortId,
        string title = "Test Assignment",
        string description = "Assignment description",
        DateTimeOffset? dueDate = null,
        decimal maxScore = 100m,
        LatePolicy latePolicy = LatePolicy.AcceptWithPenalty,
        decimal penaltyPercentPerDay = 10m,
        decimal maxPenaltyPercent = 30m,
        int? maxAttempts = null,
        string? createdBy = "admin",
        CancellationToken ct = default)
    {
        var assignment = new Assignment
        {
            Id = Guid.NewGuid(),
            CohortId = cohortId,
            Title = title,
            Description = description,
            DueDate = dueDate ?? DateTimeOffset.UtcNow.AddDays(7),
            MaxScore = maxScore,
            LatePolicy = latePolicy,
            PenaltyPercentPerDay = penaltyPercentPerDay,
            MaxPenaltyPercent = maxPenaltyPercent,
            MaxAttempts = maxAttempts,
            CreatedBy = createdBy,
            CreatedAt = DateTimeOffset.UtcNow
        };

        db.Assignments.Add(assignment);
        await db.SaveChangesAsync(ct);
        return assignment;
    }

    public static async Task<AssignmentAttachment> SeedAssignmentAttachmentAsync(
        ElevenDbContext db,
        Guid assignmentId,
        string? fileKey = null,
        string originalFileName = "brief.pdf",
        long sizeBytes = 2048L,
        CancellationToken ct = default)
    {
        var attachment = new AssignmentAttachment
        {
            Id = Guid.NewGuid(),
            AssignmentId = assignmentId,
            FileKey = fileKey ?? $"assignments/{Guid.NewGuid():N}.pdf",
            OriginalFileName = originalFileName,
            SizeBytes = sizeBytes,
            CreatedAt = DateTimeOffset.UtcNow
        };

        db.AssignmentAttachments.Add(attachment);
        await db.SaveChangesAsync(ct);
        return attachment;
    }

    public static async Task<Submission> SeedSubmissionAsync(
        ElevenDbContext db,
        Guid assignmentId,
        Guid studentId,
        int attemptNumber = 1,
        SubmissionStatus status = SubmissionStatus.Submitted,
        DateTimeOffset? submittedAt = null,
        decimal? score = null,
        decimal? penaltyPercent = null,
        decimal? finalScore = null,
        string? feedback = null,
        string? gradedBy = null,
        DateTimeOffset? gradedAt = null,
        CancellationToken ct = default)
    {
        var submission = new Submission
        {
            Id = Guid.NewGuid(),
            AssignmentId = assignmentId,
            StudentId = studentId,
            AttemptNumber = attemptNumber,
            Status = status,
            SubmittedAt = submittedAt ?? (status == SubmissionStatus.Draft ? null : DateTimeOffset.UtcNow),
            Score = score,
            PenaltyPercent = penaltyPercent,
            FinalScore = finalScore,
            Feedback = feedback,
            GradedBy = gradedBy,
            GradedAt = gradedAt,
            CreatedAt = DateTimeOffset.UtcNow
        };

        db.Submissions.Add(submission);
        await db.SaveChangesAsync(ct);
        return submission;
    }

    public static async Task<SubmissionAttachment> SeedSubmissionAttachmentAsync(
        ElevenDbContext db,
        Guid submissionId,
        string? fileKey = null,
        string originalFileName = "solution.pdf",
        long sizeBytes = 4096L,
        CancellationToken ct = default)
    {
        var attachment = new SubmissionAttachment
        {
            Id = Guid.NewGuid(),
            SubmissionId = submissionId,
            FileKey = fileKey ?? $"submissions/{Guid.NewGuid():N}.pdf",
            OriginalFileName = originalFileName,
            SizeBytes = sizeBytes,
            CreatedAt = DateTimeOffset.UtcNow
        };

        db.SubmissionAttachments.Add(attachment);
        await db.SaveChangesAsync(ct);
        return attachment;
    }

    public static async Task<(ApplicationUser Student, Enrollment Enrollment)> CreateStudentWithActivePaidEnrollmentAsync(
        ElevenDbContext db,
        Guid cohortId,
        Guid? planId = null,
        string? email = null,
        CancellationToken ct = default)
    {
        email ??= $"student_{Guid.NewGuid():N}@eleven.academy";
        var student = await EnrollmentTestData.SeedStudentUserAsync(db, email, ct);

        var studentRole = await db.Roles.FirstOrDefaultAsync(r => r.Name == Roles.Student, ct);
        if (studentRole is not null)
        {
            var hasRole = await db.UserRoles.AnyAsync(ur => ur.UserId == student.Id && ur.RoleId == studentRole.Id, ct);
            if (!hasRole)
            {
                db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = student.Id, RoleId = studentRole.Id });
                await db.SaveChangesAsync(ct);
            }
        }

        if (planId is null)
        {
            var cohort = await db.Cohorts.FindAsync([cohortId], ct);
            var courseId = cohort?.CourseId ?? Guid.NewGuid();
            var plan = new PricingPlan
            {
                Id = Guid.NewGuid(),
                CourseId = courseId,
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
            db, student.Id, cohortId, planId.Value, EnrollmentStatus.Active, ct: ct);

        var installment = await EnrollmentTestData.SeedInstallmentAsync(
            db, enrollment.Id, sequence: 1, dueDate: DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30)),
            amount: 1000m, paidAmount: 1000m, status: InstallmentStatus.Paid, ct: ct);

        var payment = await EnrollmentTestData.SeedPaymentAsync(
            db, enrollment.Id, amount: 1000m, status: PaymentStatus.Completed, ct: ct);

        await EnrollmentTestData.SeedPaymentAllocationAsync(
            db, payment.Id, installment.Id, amount: 1000m, ct: ct);

        return (student, enrollment);
    }

    public static async Task<(ApplicationUser User, Instructor Instructor)> CreateInstructorUserAsync(
        ElevenDbContext db,
        string? email = null,
        CancellationToken ct = default)
    {
        email ??= $"instructor_{Guid.NewGuid():N}@eleven.academy";
        var user = await EnrollmentTestData.SeedStudentUserAsync(db, email, ct);
        user.FirstName = "Test";
        user.LastName = "Instructor";

        var instructorRole = await db.Roles.FirstOrDefaultAsync(r => r.Name == Roles.Instructor, ct);
        if (instructorRole is not null)
        {
            var hasRole = await db.UserRoles.AnyAsync(ur => ur.UserId == user.Id && ur.RoleId == instructorRole.Id, ct);
            if (!hasRole)
            {
                db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = user.Id, RoleId = instructorRole.Id });
                await db.SaveChangesAsync(ct);
            }
        }

        var instructor = new Instructor
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            IsActive = true,
            DisplayOrder = 1,
            CreatedAt = DateTimeOffset.UtcNow,
            Translations =
            [
                new InstructorTranslation
                {
                    LanguageCode = "en",
                    Name = $"{user.FirstName} {user.LastName}",
                    Bio = "Experienced instructor"
                },
                new InstructorTranslation
                {
                    LanguageCode = "ar",
                    Name = "مدرب تجريبي",
                    Bio = "مدرب ذو خبرة"
                }
            ]
        };

        db.Instructors.Add(instructor);
        await db.SaveChangesAsync(ct);

        return (user, instructor);
    }
}

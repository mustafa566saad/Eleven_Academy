using Eleven.Application.Assignments.DTOs;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Notifications.Interfaces;
using Eleven.Domain.Assignments;
using Eleven.Domain.Common;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Entities;
using Eleven.Domain.Notifications;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Eleven.Infrastructure.Catalog.Assignments;

public class AssignmentService(
    ElevenDbContext dbContext,
    IInstructorOwnershipService ownershipService,
    IEnumerable<IDeletionGuard<Assignment>> deletionGuards,
    IUploadService uploadService,
    IDateTimeProvider dateTimeProvider,
    ICurrentUserService currentUserService,
    Eleven.Application.Notifications.Interfaces.INotificationSender notificationSender,
    ILogger<AssignmentService> logger) : IAssignmentService
{
    public async Task<Result<AssignmentDetailDto>> CreateAsync(
        Guid cohortId,
        string title,
        string description,
        DateTimeOffset dueDate,
        decimal maxScore,
        LatePolicy latePolicy,
        decimal penaltyPercentPerDay,
        decimal maxPenaltyPercent,
        int? maxAttempts,
        CancellationToken ct = default)
    {
        var authResult = await ownershipService.EnsureCanManageCohortAsync(cohortId, ct);
        if (!authResult.IsSuccess)
        {
            return Result.Failure<AssignmentDetailDto>(authResult.Error);
        }

        var cohortExists = await dbContext.Cohorts
            .AsNoTracking()
            .AnyAsync(c => c.Id == cohortId, ct);

        if (!cohortExists)
        {
            return Result.Failure<AssignmentDetailDto>(
                Error.NotFound("Cohort.NotFound", $"Cohort '{cohortId}' was not found."));
        }

        var actorId = currentUserService.UserId?.ToString();
        var now = dateTimeProvider.UtcNowOffset;

        var assignment = new Assignment
        {
            Id = Guid.NewGuid(),
            CohortId = cohortId,
            Title = title.Trim(),
            Description = description.Trim(),
            DueDate = dueDate.ToUniversalTime(),
            MaxScore = maxScore,
            LatePolicy = latePolicy,
            PenaltyPercentPerDay = penaltyPercentPerDay,
            MaxPenaltyPercent = maxPenaltyPercent,
            MaxAttempts = maxAttempts,
            CreatedBy = actorId,
            CreatedAt = now
        };

        dbContext.Assignments.Add(assignment);
        await dbContext.SaveChangesAsync(ct);

        var recipients = await (
            from e in dbContext.Enrollments.AsNoTracking()
            join u in dbContext.Users.AsNoTracking() on e.StudentId equals u.Id
            where e.CohortId == assignment.CohortId &&
                  e.Status == EnrollmentStatus.Active &&
                  u.IsActive &&
                  !u.IsDeleted
            select new NotificationRecipient(u.Id, u.Email)
        ).Distinct().ToListAsync(ct);

        if (recipients.Count > 0)
        {
            var content = NotificationMessageBuilder.ForAssignmentCreated(
                assignment.Title,
                assignment.DueDate);

            await notificationSender.SendAsync(
                recipients,
                NotificationType.AssignmentCreated,
                content,
                relatedEntityId: assignment.Id,
                sendEmail: true,
                ct);
        }

        logger.LogInformation("Created assignment {AssignmentId} for cohort {CohortId}", assignment.Id, cohortId);

        return Result.Success(ToDetailDto(assignment, Array.Empty<AssignmentAttachmentDto>()));
    }

    public async Task<Result<PagedResult<AssignmentSummaryDto>>> GetByCohortAsync(
        Guid cohortId,
        string? filter,
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        var authResult = await ownershipService.EnsureCanManageCohortAsync(cohortId, ct);
        if (!authResult.IsSuccess)
        {
            return Result.Failure<PagedResult<AssignmentSummaryDto>>(authResult.Error);
        }

        var cohortExists = await dbContext.Cohorts
            .AsNoTracking()
            .AnyAsync(c => c.Id == cohortId, ct);

        if (!cohortExists)
        {
            return Result.Failure<PagedResult<AssignmentSummaryDto>>(
                Error.NotFound("Cohort.NotFound", $"Cohort '{cohortId}' was not found."));
        }

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var now = dateTimeProvider.UtcNowOffset;
        var query = dbContext.Assignments
            .AsNoTracking()
            .Where(a => a.CohortId == cohortId);

        if (string.Equals(filter?.Trim(), "upcoming", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(a => a.DueDate >= now);
        }
        else if (string.Equals(filter?.Trim(), "past", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(a => a.DueDate < now);
        }

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderBy(a => a.DueDate)
            .ThenBy(a => a.CreatedAt)
            .ThenBy(a => a.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new AssignmentSummaryDto(
                a.Id,
                a.CohortId,
                a.Title,
                a.Description,
                a.DueDate,
                a.MaxScore,
                a.LatePolicy,
                a.PenaltyPercentPerDay,
                a.MaxPenaltyPercent,
                a.MaxAttempts,
                a.Attachments.Count(att => !att.IsDeleted),
                a.CreatedBy,
                a.CreatedAt,
                a.UpdatedAt))
            .ToListAsync(ct);

        return Result.Success(new PagedResult<AssignmentSummaryDto>(items, totalCount, page, pageSize));
    }

    public async Task<Result<AssignmentDetailDto>> GetByIdAsync(
        Guid id,
        CancellationToken ct = default)
    {
        var assignment = await dbContext.Assignments
            .AsNoTracking()
            .Where(a => a.Id == id)
            .Select(a => new AssignmentDetailDto(
                a.Id,
                a.CohortId,
                a.Title,
                a.Description,
                a.DueDate,
                a.MaxScore,
                a.LatePolicy,
                a.PenaltyPercentPerDay,
                a.MaxPenaltyPercent,
                a.MaxAttempts,
                a.CreatedBy,
                a.CreatedAt,
                a.UpdatedAt,
                a.Attachments
                    .Where(att => !att.IsDeleted)
                    .OrderBy(att => att.CreatedAt)
                    .Select(att => new AssignmentAttachmentDto(
                        att.Id,
                        att.OriginalFileName,
                        att.SizeBytes,
                        "/api/v1/files/" + att.FileKey,
                        att.CreatedAt))
                    .ToList()))
            .FirstOrDefaultAsync(ct);

        if (assignment is null)
        {
            return Result.Failure<AssignmentDetailDto>(
                Error.NotFound("Assignment.NotFound", $"Assignment '{id}' was not found."));
        }

        var authResult = await ownershipService.EnsureCanManageCohortAsync(assignment.CohortId, ct);
        if (!authResult.IsSuccess)
        {
            return Result.Failure<AssignmentDetailDto>(authResult.Error);
        }

        return Result.Success(assignment);
    }

    public async Task<Result<AssignmentDetailDto>> UpdateAsync(
        Guid id,
        string title,
        string description,
        DateTimeOffset dueDate,
        decimal maxScore,
        LatePolicy latePolicy,
        decimal penaltyPercentPerDay,
        decimal maxPenaltyPercent,
        int? maxAttempts,
        CancellationToken ct = default)
    {
        var assignment = await dbContext.Assignments
            .FirstOrDefaultAsync(a => a.Id == id, ct);

        if (assignment is null)
        {
            return Result.Failure<AssignmentDetailDto>(
                Error.NotFound("Assignment.NotFound", $"Assignment '{id}' was not found."));
        }

        var authResult = await ownershipService.EnsureCanManageCohortAsync(assignment.CohortId, ct);
        if (!authResult.IsSuccess)
        {
            return Result.Failure<AssignmentDetailDto>(authResult.Error);
        }

        var maxGradedScore = await dbContext.Submissions
            .AsNoTracking()
            .Where(s => s.AssignmentId == id && !s.IsDeleted && s.Score.HasValue)
            .Select(s => s.Score)
            .MaxAsync(ct);

        if (maxGradedScore.HasValue && maxScore < maxGradedScore.Value)
        {
            return Result.Failure<AssignmentDetailDto>(Error.Validation(
                "Assignment.MaxScoreBelowGraded",
                $"MaxScore ({maxScore}) cannot be lower than an already graded score ({maxGradedScore.Value})."));
        }

        assignment.Title = title.Trim();
        assignment.Description = description.Trim();
        assignment.DueDate = dueDate.ToUniversalTime();
        assignment.MaxScore = maxScore;
        assignment.LatePolicy = latePolicy;
        assignment.PenaltyPercentPerDay = penaltyPercentPerDay;
        assignment.MaxPenaltyPercent = maxPenaltyPercent;
        assignment.MaxAttempts = maxAttempts;
        assignment.UpdatedAt = dateTimeProvider.UtcNowOffset;
        assignment.UpdatedBy = currentUserService.UserId?.ToString();

        await dbContext.SaveChangesAsync(ct);

        var attachments = await dbContext.AssignmentAttachments
            .AsNoTracking()
            .Where(att => att.AssignmentId == id && !att.IsDeleted)
            .OrderBy(att => att.CreatedAt)
            .Select(att => new AssignmentAttachmentDto(
                att.Id,
                att.OriginalFileName,
                att.SizeBytes,
                "/api/v1/files/" + att.FileKey,
                att.CreatedAt))
            .ToListAsync(ct);

        logger.LogInformation("Updated assignment {AssignmentId} for cohort {CohortId}", assignment.Id, assignment.CohortId);

        return Result.Success(ToDetailDto(assignment, attachments));
    }

    public async Task<Result> DeleteAsync(
        Guid id,
        CancellationToken ct = default)
    {
        var assignment = await dbContext.Assignments
            .FirstOrDefaultAsync(a => a.Id == id, ct);

        if (assignment is null)
        {
            return Result.Failure(
                Error.NotFound("Assignment.NotFound", $"Assignment '{id}' was not found."));
        }

        var authResult = await ownershipService.EnsureCanManageCohortAsync(assignment.CohortId, ct);
        if (!authResult.IsSuccess)
        {
            return Result.Failure(authResult.Error);
        }

        foreach (var guard in deletionGuards)
        {
            var guardResult = await guard.CanDeleteAsync(id, ct);
            if (!guardResult.IsSuccess)
            {
                return guardResult;
            }
        }

        var attachments = await dbContext.AssignmentAttachments
            .Where(att => att.AssignmentId == id && !att.IsDeleted)
            .ToListAsync(ct);

        var now = dateTimeProvider.UtcNowOffset;
        var actorId = currentUserService.UserId?.ToString();

        assignment.IsDeleted = true;
        assignment.DeletedAt = now;
        assignment.UpdatedAt = now;
        assignment.UpdatedBy = actorId;

        var fileKeys = new List<string>(attachments.Count);
        foreach (var att in attachments)
        {
            att.IsDeleted = true;
            att.DeletedAt = now;
            fileKeys.Add(att.FileKey);
        }

        await dbContext.SaveChangesAsync(ct);

        logger.LogInformation("Soft-deleted assignment {AssignmentId} for cohort {CohortId}", assignment.Id, assignment.CohortId);

        if (fileKeys.Count > 0)
        {
            await uploadService.DeleteAsync(fileKeys, ct);
        }

        return Result.Success();
    }

    private static AssignmentDetailDto ToDetailDto(
        Assignment assignment,
        IReadOnlyList<AssignmentAttachmentDto> attachments) => new(
            assignment.Id,
            assignment.CohortId,
            assignment.Title,
            assignment.Description,
            assignment.DueDate,
            assignment.MaxScore,
            assignment.LatePolicy,
            assignment.PenaltyPercentPerDay,
            assignment.MaxPenaltyPercent,
            assignment.MaxAttempts,
            assignment.CreatedBy,
            assignment.CreatedAt,
            assignment.UpdatedAt,
            attachments);
}

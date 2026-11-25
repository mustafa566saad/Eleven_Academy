using Eleven.Application.Common.Interfaces;
using Eleven.Application.Me.Assignments.DTOs;
using Eleven.Application.Notifications.Interfaces;
using Eleven.Application.Submissions.DTOs;
using Eleven.Domain.Assignments;
using Eleven.Domain.Common;
using Eleven.Domain.Enums;
using Eleven.Domain.Notifications;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Eleven.Infrastructure.Catalog.Submissions;

public class GradingService(
    ElevenDbContext dbContext,
    IInstructorOwnershipService ownershipService,
    IDateTimeProvider dateTimeProvider,
    ICurrentUserService currentUserService,
    ILogger<GradingService> logger,
    Eleven.Application.Notifications.Interfaces.INotificationSender? notificationSender = null) : IGradingService
{
    public async Task<Result<PagedResult<InstructorSubmissionSummaryDto>>> GetByAssignmentAsync(
        Guid assignmentId,
        bool? graded,
        bool? late,
        string? attempts,
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        var assignment = await dbContext.Assignments
            .AsNoTracking()
            .Where(a => a.Id == assignmentId && !a.IsDeleted)
            .Select(a => new { a.Id, a.CohortId })
            .FirstOrDefaultAsync(ct);

        if (assignment is null)
        {
            return Result.Failure<PagedResult<InstructorSubmissionSummaryDto>>(
                Error.NotFound("Assignment.NotFound", $"Assignment '{assignmentId}' was not found."));
        }

        var authResult = await ownershipService.EnsureCanManageCohortAsync(assignment.CohortId, ct);
        if (!authResult.IsSuccess)
        {
            return Result.Failure<PagedResult<InstructorSubmissionSummaryDto>>(authResult.Error);
        }

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var includeAllAttempts = string.Equals(attempts?.Trim(), "all", StringComparison.OrdinalIgnoreCase);

        var query = dbContext.Submissions
            .AsNoTracking()
            .Where(s => s.AssignmentId == assignmentId && !s.IsDeleted);

        if (!includeAllAttempts)
        {
            query = query.Where(s => s.AttemptNumber == dbContext.Submissions
                .Where(other => other.AssignmentId == assignmentId && other.StudentId == s.StudentId && !other.IsDeleted)
                .Max(other => other.AttemptNumber));
        }

        if (graded.HasValue)
        {
            query = graded.Value
                ? query.Where(s => s.Status == SubmissionStatus.Graded)
                : query.Where(s => s.Status != SubmissionStatus.Graded);
        }

        if (late.HasValue)
        {
            query = query.Where(s => s.IsLate == late.Value);
        }

        var totalCount = await query.CountAsync(ct);

        var items = await (
            from s in query
            join u in dbContext.Users.AsNoTracking().IgnoreQueryFilters() on s.StudentId equals u.Id into users
            from u in users.DefaultIfEmpty()
            orderby s.SubmittedAt descending, s.AttemptNumber descending, s.Id
            select new InstructorSubmissionSummaryDto(
                s.Id,
                s.AssignmentId,
                s.StudentId,
                u != null ? (u.FirstName + " " + u.LastName).Trim() : string.Empty,
                s.AttemptNumber,
                s.SubmittedAt,
                s.IsLate,
                s.Status,
                s.Score,
                s.PenaltyPercent,
                s.FinalScore,
                s.GradedAt)
        )
        .Skip((page - 1) * pageSize)
        .Take(pageSize)
        .ToListAsync(ct);

        return Result.Success(new PagedResult<InstructorSubmissionSummaryDto>(items, totalCount, page, pageSize));
    }

    public async Task<Result<InstructorSubmissionDetailDto>> GetByIdAsync(
        Guid submissionId,
        CancellationToken ct = default)
    {
        var raw = await (
            from s in dbContext.Submissions.AsNoTracking()
            join a in dbContext.Assignments.AsNoTracking() on s.AssignmentId equals a.Id
            join u in dbContext.Users.AsNoTracking().IgnoreQueryFilters() on s.StudentId equals u.Id into users
            from u in users.DefaultIfEmpty()
            where s.Id == submissionId && !s.IsDeleted && !a.IsDeleted
            select new
            {
                s.Id,
                s.AssignmentId,
                a.CohortId,
                s.StudentId,
                StudentDisplayName = u != null ? (u.FirstName + " " + u.LastName).Trim() : string.Empty,
                s.AttemptNumber,
                s.Status,
                s.ResponseText,
                s.SubmittedAt,
                s.IsLate,
                s.Score,
                s.PenaltyPercent,
                s.FinalScore,
                s.Feedback,
                s.GradedAt,
                s.GradedBy,
                Attachments = s.Attachments
                    .Where(att => !att.IsDeleted)
                    .OrderBy(att => att.CreatedAt)
                    .Select(att => new StudentSubmissionAttachmentDto(
                        att.Id,
                        att.OriginalFileName,
                        att.SizeBytes,
                        "/api/v1/files/" + att.FileKey,
                        att.CreatedAt))
                    .ToList()
            }
        ).FirstOrDefaultAsync(ct);

        if (raw is null)
        {
            return Result.Failure<InstructorSubmissionDetailDto>(
                Error.NotFound("Submission.NotFound", $"Submission '{submissionId}' was not found."));
        }

        var authResult = await ownershipService.EnsureCanManageCohortAsync(raw.CohortId, ct);
        if (!authResult.IsSuccess)
        {
            return Result.Failure<InstructorSubmissionDetailDto>(authResult.Error);
        }

        var earlierAttempts = await dbContext.Submissions
            .AsNoTracking()
            .Where(s => s.AssignmentId == raw.AssignmentId
                && s.StudentId == raw.StudentId
                && s.AttemptNumber < raw.AttemptNumber
                && !s.IsDeleted)
            .OrderByDescending(s => s.AttemptNumber)
            .Select(s => new InstructorEarlierAttemptDto(
                s.Id,
                s.AttemptNumber,
                s.SubmittedAt,
                s.IsLate,
                s.Status,
                s.Score,
                s.PenaltyPercent,
                s.FinalScore,
                s.GradedAt))
            .ToListAsync(ct);

        return Result.Success(new InstructorSubmissionDetailDto(
            raw.Id,
            raw.AssignmentId,
            raw.CohortId,
            raw.StudentId,
            raw.StudentDisplayName,
            raw.AttemptNumber,
            raw.Status,
            raw.ResponseText,
            raw.SubmittedAt,
            raw.IsLate,
            raw.Score,
            raw.PenaltyPercent,
            raw.FinalScore,
            raw.Feedback,
            raw.GradedAt,
            raw.GradedBy,
            raw.Attachments,
            earlierAttempts));
    }

    public async Task<Result<InstructorSubmissionDetailDto>> GradeAsync(
        Guid submissionId,
        decimal score,
        string? feedback,
        CancellationToken ct = default)
    {
        var submission = await dbContext.Submissions
            .Include(s => s.Assignment)
            .FirstOrDefaultAsync(s => s.Id == submissionId && !s.IsDeleted, ct);

        if (submission is null || submission.Assignment is null || submission.Assignment.IsDeleted)
        {
            return Result.Failure<InstructorSubmissionDetailDto>(
                Error.NotFound("Submission.NotFound", $"Submission '{submissionId}' was not found."));
        }

        var authResult = await ownershipService.EnsureCanManageCohortAsync(submission.Assignment.CohortId, ct);
        if (!authResult.IsSuccess)
        {
            return Result.Failure<InstructorSubmissionDetailDto>(authResult.Error);
        }

        var latestAttemptNumber = await dbContext.Submissions
            .AsNoTracking()
            .Where(s => s.AssignmentId == submission.AssignmentId
                && s.StudentId == submission.StudentId
                && !s.IsDeleted)
            .MaxAsync(s => s.AttemptNumber, ct);

        if (submission.AttemptNumber < latestAttemptNumber)
        {
            return Result.Failure<InstructorSubmissionDetailDto>(Error.Conflict(
                "Grading.NotLatestAttempt",
                "Only the latest submission attempt can be graded."));
        }

        var scoreValidation = GradingRules.ValidateScore(score, submission.Assignment.MaxScore);
        if (!scoreValidation.IsSuccess)
        {
            return Result.Failure<InstructorSubmissionDetailDto>(scoreValidation.Error);
        }

        var feedbackValidation = GradingRules.ValidateFeedback(feedback);
        if (!feedbackValidation.IsSuccess)
        {
            return Result.Failure<InstructorSubmissionDetailDto>(feedbackValidation.Error);
        }

        var lateSettings = new LateSettings(
            submission.Assignment.LatePolicy,
            submission.Assignment.PenaltyPercentPerDay,
            submission.Assignment.MaxPenaltyPercent);

        var submittedAt = submission.SubmittedAt ?? submission.CreatedAt;
        var penaltyPercent = LateRules.PenaltyPercent(lateSettings, submission.Assignment.DueDate, submittedAt);
        var finalScore = LateRules.FinalScore(score, penaltyPercent);

        var now = dateTimeProvider.UtcNowOffset;
        var graderId = currentUserService.UserId?.ToString();

        var strategy = dbContext.Database.CreateExecutionStrategy();
        var gradeTxResult = await strategy.ExecuteAsync(async () =>
        {
            await using var tx = dbContext.Database.IsRelational()
                ? await dbContext.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct)
                : null;

            var txLatestAttempt = await dbContext.Submissions
                .AsNoTracking()
                .Where(s => s.AssignmentId == submission.AssignmentId
                    && s.StudentId == submission.StudentId
                    && !s.IsDeleted)
                .MaxAsync(s => s.AttemptNumber, ct);

            if (submission.AttemptNumber < txLatestAttempt)
            {
                return Result.Failure(Error.Conflict(
                    "Grading.NotLatestAttempt",
                    "Only the latest submission attempt can be graded."));
            }

            submission.Status = SubmissionStatus.Graded;
            submission.Score = score;
            submission.PenaltyPercent = penaltyPercent;
            submission.FinalScore = finalScore;
            submission.Feedback = feedback;
            submission.GradedAt = now;
            submission.GradedBy = graderId;
            submission.UpdatedAt = now;
            submission.UpdatedBy = graderId;

            try
            {
                await dbContext.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Result.Failure(Error.Conflict(
                    "Grading.ConcurrencyConflict",
                    "The submission was modified concurrently. Please reload and try again."));
            }

            if (tx is not null)
            {
                await tx.CommitAsync(ct);
            }

            return Result.Success();
        });

        if (!gradeTxResult.IsSuccess)
        {
            return Result.Failure<InstructorSubmissionDetailDto>(gradeTxResult.Error);
        }

        if (notificationSender is not null)
        {
            var recipient = await dbContext.Users
                .AsNoTracking()
                .Where(u => u.Id == submission.StudentId && u.IsActive && !u.IsDeleted)
                .Select(u => new NotificationRecipient(u.Id, u.Email))
                .FirstOrDefaultAsync(ct);

            if (recipient is not null)
            {
                var content = NotificationMessageBuilder.ForSubmissionGraded(
                    submission.Assignment.Title,
                    finalScore,
                    submission.Assignment.MaxScore);

                await notificationSender.SendAsync(
                    [recipient],
                    NotificationType.SubmissionGraded,
                    content,
                    relatedEntityId: submission.Id,
                    sendEmail: true,
                    ct);
            }
        }

        logger.LogInformation(
            "Graded submission {SubmissionId} for assignment {AssignmentId} by user {UserId}",
            submission.Id,
            submission.AssignmentId,
            graderId);

        return await GetByIdAsync(submissionId, ct);
    }
}

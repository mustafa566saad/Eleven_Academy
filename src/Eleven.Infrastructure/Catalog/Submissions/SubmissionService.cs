using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Application.Common.Uploads;
using Eleven.Application.Me.Assignments.DTOs;
using Eleven.Application.Submissions.Submit;
using Eleven.Domain.Assignments;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Enums;
using Eleven.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Catalog.Submissions;

public class SubmissionService(
    ElevenDbContext dbContext,
    ICurrentUserService currentUserService,
    IEnrollmentAccessService enrollmentAccessService,
    IUploadService uploadService,
    IOptions<UploadPolicyOptions> uploadPolicyOptions,
    IDateTimeProvider dateTimeProvider,
    ILogger<SubmissionService> logger) : ISubmissionService
{
    private const int MaxResponseTextLength = 10000;

    public async Task<Result<StudentSubmissionDetailDto>> SubmitAsync(
        Guid assignmentId,
        SubmitSubmissionRequest request,
        CancellationToken ct = default)
    {
        var userId = currentUserService.UserId;
        if (!userId.HasValue)
        {
            return Result.Failure<StudentSubmissionDetailDto>(
                Error.Unauthorized("Auth.Unauthorized", "User is not authenticated."));
        }

        var studentId = userId.Value;

        // 1. Assignment exists + enrollment access Allowed for its cohort
        var assignment = await dbContext.Assignments
            .AsNoTracking()
            .Where(a => a.Id == assignmentId && !a.IsDeleted)
            .Select(a => new
            {
                a.Id,
                a.CohortId,
                a.DueDate,
                a.LatePolicy,
                a.PenaltyPercentPerDay,
                a.MaxPenaltyPercent,
                a.MaxAttempts
            })
            .FirstOrDefaultAsync(ct);

        if (assignment is null)
        {
            return Result.Failure<StudentSubmissionDetailDto>(
                Error.NotFound("Assignment.NotFound", $"Assignment '{assignmentId}' was not found."));
        }

        var decision = await enrollmentAccessService.CheckAsync(studentId, assignment.CohortId, ct);
        if (decision != AccessDecision.Allowed)
        {
            var accessError = decision switch
            {
                AccessDecision.DeniedOverdue => Error.Forbidden("Access.PaymentOverdue", "Enrollment payment is overdue."),
                AccessDecision.DeniedStatus => Error.Forbidden("Access.NotActive", "Enrollment is not active."),
                AccessDecision.NotEnrolled => Error.Forbidden("Access.NotEnrolled", "Student is not enrolled in this cohort."),
                _ => Error.Forbidden("Access.Forbidden", "Access denied.")
            };

            return Result.Failure<StudentSubmissionDetailDto>(accessError);
        }

        // 2. Content & file count validation (store ResponseText raw without HTML processing)
        var files = request.Files ?? Array.Empty<SubmissionUploadFile>();
        var hasText = !string.IsNullOrWhiteSpace(request.ResponseText);
        if (!hasText && files.Count == 0)
        {
            return Result.Failure<StudentSubmissionDetailDto>(
                Error.Validation("Submission.Empty", "Either response text or at least one file is required."));
        }

        if (request.ResponseText is not null && request.ResponseText.Length > MaxResponseTextLength)
        {
            return Result.Failure<StudentSubmissionDetailDto>(
                Error.Validation(
                    "Submission.ResponseTooLong",
                    $"ResponseText cannot exceed {MaxResponseTextLength} characters."));
        }

        var maxFiles = uploadPolicyOptions.Value.GetPolicy(UploadCategory.SubmissionAttachments).MaxFiles;
        if (files.Count > maxFiles)
        {
            return Result.Failure<StudentSubmissionDetailDto>(
                Error.Validation(
                    "Submission.TooManyFiles",
                    $"At most {maxFiles} files may be attached per submission."));
        }

        // 3. Resubmission / attempt evaluation (Correction C1 / T10)
        var existingAttempts = await dbContext.Submissions
            .AsNoTracking()
            .Where(s => s.AssignmentId == assignmentId && s.StudentId == studentId && !s.IsDeleted)
            .OrderByDescending(s => s.AttemptNumber)
            .Select(s => new { s.AttemptNumber, s.Status })
            .ToListAsync(ct);

        var attemptsSoFar = existingAttempts.Count;
        var latestAttemptNumber = attemptsSoFar > 0 ? existingAttempts[0].AttemptNumber : 0;
        var latestGraded = attemptsSoFar > 0 && existingAttempts[0].Status == SubmissionStatus.Graded;

        var resubmitResult = SubmissionAttemptRules.CanResubmit(attemptsSoFar, assignment.MaxAttempts, latestGraded);
        if (!resubmitResult.IsSuccess)
        {
            return Result.Failure<StudentSubmissionDetailDto>(resubmitResult.Error);
        }

        var attemptNumber = SubmissionAttemptRules.NextAttemptNumber(latestAttemptNumber);

        // 4. Late-policy evaluation using IDateTimeProvider
        var now = dateTimeProvider.UtcNowOffset;
        var lateSettings = new LateSettings(
            assignment.LatePolicy,
            assignment.PenaltyPercentPerDay,
            assignment.MaxPenaltyPercent);

        var canSubmitResult = LateRules.CanSubmit(lateSettings, assignment.DueDate, now);
        if (!canSubmitResult.IsSuccess)
        {
            return Result.Failure<StudentSubmissionDetailDto>(
                Error.Conflict(canSubmitResult.Error.Code, canSubmitResult.Error.Description));
        }

        var isLate = LateRules.IsLate(assignment.DueDate, now);

        // 5. Save files first via IUploadService, then insert Submission + Attachments in ONE SaveChanges
        var folder = $"private/submissions/{assignmentId}/{studentId}";
        var savedFiles = new List<StoredFile>(files.Count);

        foreach (var file in files)
        {
            var uploadResult = await uploadService.SaveAsync(
                UploadCategory.SubmissionAttachments,
                folder,
                file.Stream,
                file.FileName,
                ct);

            if (!uploadResult.IsSuccess)
            {
                if (savedFiles.Count > 0)
                {
                    await uploadService.DeleteAsync(savedFiles.Select(f => f.Key), CancellationToken.None);
                }

                return Result.Failure<StudentSubmissionDetailDto>(uploadResult.Error);
            }

            savedFiles.Add(uploadResult.Value);
        }

        var submissionId = Guid.NewGuid();
        var submission = new Submission
        {
            Id = submissionId,
            AssignmentId = assignmentId,
            StudentId = studentId,
            AttemptNumber = attemptNumber,
            Status = SubmissionStatus.Submitted,
            ResponseText = request.ResponseText,
            SubmittedAt = now,
            IsLate = isLate,
            CreatedBy = studentId.ToString(),
            CreatedAt = now
        };

        foreach (var stored in savedFiles)
        {
            submission.Attachments.Add(new SubmissionAttachment
            {
                Id = Guid.NewGuid(),
                SubmissionId = submissionId,
                FileKey = stored.Key,
                OriginalFileName = stored.OriginalFileName,
                SizeBytes = stored.SizeBytes,
                CreatedAt = now
            });
        }

        dbContext.Submissions.Add(submission);

        try
        {
            await dbContext.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            if (savedFiles.Count > 0)
            {
                await uploadService.DeleteAsync(savedFiles.Select(f => f.Key), CancellationToken.None);
            }

            return Result.Failure<StudentSubmissionDetailDto>(
                Error.Conflict(
                    "Submission.ConcurrentAttempt",
                    "A concurrent submission attempt was detected. Please try again."));
        }
        catch
        {
            if (savedFiles.Count > 0)
            {
                await uploadService.DeleteAsync(savedFiles.Select(f => f.Key), CancellationToken.None);
            }

            throw;
        }

        logger.LogInformation(
            "Recorded submission {SubmissionId} attempt {AttemptNumber} for assignment {AssignmentId} by user {UserId}",
            submission.Id,
            submission.AttemptNumber,
            assignmentId,
            studentId);

        var attachmentDtos = submission.Attachments
            .Select(att => new StudentSubmissionAttachmentDto(
                att.Id,
                att.OriginalFileName,
                att.SizeBytes,
                "/api/v1/files/" + att.FileKey,
                att.CreatedAt))
            .ToList();

        return Result.Success(new StudentSubmissionDetailDto(
            submission.Id,
            submission.AssignmentId,
            assignment.CohortId,
            submission.AttemptNumber,
            submission.Status,
            submission.ResponseText,
            submission.SubmittedAt,
            submission.IsLate,
            null,
            null,
            null,
            null,
            null,
            attachmentDtos));
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex)
    {
        return ex.InnerException is SqlException sqlEx && (sqlEx.Number == 2601 || sqlEx.Number == 2627);
    }
}

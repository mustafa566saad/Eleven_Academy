using Eleven.Application.Assignments.DTOs;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Me.Assignments.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Enums;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Assignments;

public class StudentAssignmentQueryService(
    ElevenDbContext dbContext,
    ICurrentUserService currentUserService,
    IEnrollmentAccessService accessService) : IStudentAssignmentQueryService
{
    public async Task<Result<PagedResult<StudentAssignmentDto>>> GetCohortAssignmentsAsync(
        Guid cohortId,
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        var studentId = currentUserService.UserId;
        if (!studentId.HasValue)
        {
            return Result.Failure<PagedResult<StudentAssignmentDto>>(
                Error.Unauthorized("Auth.Unauthorized", "User is not authenticated."));
        }

        var accessError = await EnsureCohortAccessAsync(studentId.Value, cohortId, ct);
        if (accessError is not null)
        {
            return Result.Failure<PagedResult<StudentAssignmentDto>>(accessError);
        }

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var uid = studentId.Value;

        var query = dbContext.Assignments
            .AsNoTracking()
            .Where(a => a.CohortId == cohortId);

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderBy(a => a.DueDate)
            .ThenBy(a => a.CreatedAt)
            .ThenBy(a => a.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new StudentAssignmentDto(
                a.Id,
                a.CohortId,
                a.Title,
                a.Description,
                a.DueDate,
                a.MaxScore,
                a.MaxAttempts,
                new StudentAssignmentLatePolicyDto(a.LatePolicy, a.PenaltyPercentPerDay, a.MaxPenaltyPercent),
                a.Attachments
                    .Where(att => !att.IsDeleted)
                    .OrderBy(att => att.CreatedAt)
                    .Select(att => new AssignmentAttachmentDto(
                        att.Id,
                        att.OriginalFileName,
                        att.SizeBytes,
                        "/api/v1/files/" + att.FileKey,
                        att.CreatedAt))
                    .ToList(),
                a.Submissions
                    .Where(s => s.StudentId == uid && !s.IsDeleted)
                    .OrderByDescending(s => s.AttemptNumber)
                    .Select(s => new StudentLatestSubmissionDto(
                        s.Id,
                        s.AttemptNumber,
                        s.SubmittedAt,
                        s.IsLate,
                        s.Status,
                        s.Status == SubmissionStatus.Graded ? s.FinalScore : null,
                        a.Submissions.Count(sub => sub.StudentId == uid && !sub.IsDeleted),
                        a.MaxAttempts,
                        s.Status != SubmissionStatus.Graded &&
                            (!a.MaxAttempts.HasValue ||
                             a.Submissions.Count(sub => sub.StudentId == uid && !sub.IsDeleted) < a.MaxAttempts.Value)))
                    .FirstOrDefault()))
            .ToListAsync(ct);

        return Result.Success(new PagedResult<StudentAssignmentDto>(items, totalCount, page, pageSize));
    }

    public async Task<Result<StudentSubmissionDetailDto>> GetSubmissionByIdAsync(
        Guid submissionId,
        CancellationToken ct = default)
    {
        var studentId = currentUserService.UserId;
        if (!studentId.HasValue)
        {
            return Result.Failure<StudentSubmissionDetailDto>(
                Error.Unauthorized("Auth.Unauthorized", "User is not authenticated."));
        }

        var uid = studentId.Value;

        var submission = await dbContext.Submissions
            .AsNoTracking()
            .Where(s => s.Id == submissionId && s.StudentId == uid && !s.IsDeleted && s.Assignment != null && !s.Assignment.IsDeleted)
            .Select(s => new StudentSubmissionDetailDto(
                s.Id,
                s.AssignmentId,
                s.Assignment!.CohortId,
                s.AttemptNumber,
                s.Status,
                s.ResponseText,
                s.SubmittedAt,
                s.IsLate,
                s.Status == SubmissionStatus.Graded ? s.Score : null,
                s.Status == SubmissionStatus.Graded ? s.PenaltyPercent : null,
                s.Status == SubmissionStatus.Graded ? s.FinalScore : null,
                s.Status == SubmissionStatus.Graded ? s.Feedback : null,
                s.Status == SubmissionStatus.Graded ? s.GradedAt : null,
                s.Attachments
                    .Where(att => !att.IsDeleted)
                    .OrderBy(att => att.CreatedAt)
                    .Select(att => new StudentSubmissionAttachmentDto(
                        att.Id,
                        att.OriginalFileName,
                        att.SizeBytes,
                        "/api/v1/files/" + att.FileKey,
                        att.CreatedAt))
                    .ToList()))
            .FirstOrDefaultAsync(ct);

        if (submission is null)
        {
            return Result.Failure<StudentSubmissionDetailDto>(
                Error.NotFound("Submission.NotFound", $"Submission '{submissionId}' was not found."));
        }

        var accessError = await EnsureCohortAccessAsync(uid, submission.CohortId, ct);
        if (accessError is not null)
        {
            return Result.Failure<StudentSubmissionDetailDto>(accessError);
        }

        return Result.Success(submission);
    }

    public async Task<Result<IReadOnlyList<StudentSubmissionDetailDto>>> GetAssignmentSubmissionsAsync(
        Guid assignmentId,
        CancellationToken ct = default)
    {
        var studentId = currentUserService.UserId;
        if (!studentId.HasValue)
        {
            return Result.Failure<IReadOnlyList<StudentSubmissionDetailDto>>(
                Error.Unauthorized("Auth.Unauthorized", "User is not authenticated."));
        }

        var uid = studentId.Value;

        var assignment = await dbContext.Assignments
            .AsNoTracking()
            .Where(a => a.Id == assignmentId && !a.IsDeleted)
            .Select(a => new { a.Id, a.CohortId })
            .FirstOrDefaultAsync(ct);

        if (assignment is null)
        {
            return Result.Failure<IReadOnlyList<StudentSubmissionDetailDto>>(
                Error.NotFound("Assignment.NotFound", $"Assignment '{assignmentId}' was not found."));
        }

        var accessError = await EnsureCohortAccessAsync(uid, assignment.CohortId, ct);
        if (accessError is not null)
        {
            return Result.Failure<IReadOnlyList<StudentSubmissionDetailDto>>(accessError);
        }

        var attempts = await dbContext.Submissions
            .AsNoTracking()
            .Where(s => s.AssignmentId == assignmentId && s.StudentId == uid && !s.IsDeleted)
            .OrderByDescending(s => s.AttemptNumber)
            .Select(s => new StudentSubmissionDetailDto(
                s.Id,
                s.AssignmentId,
                assignment.CohortId,
                s.AttemptNumber,
                s.Status,
                s.ResponseText,
                s.SubmittedAt,
                s.IsLate,
                s.Status == SubmissionStatus.Graded ? s.Score : null,
                s.Status == SubmissionStatus.Graded ? s.PenaltyPercent : null,
                s.Status == SubmissionStatus.Graded ? s.FinalScore : null,
                s.Status == SubmissionStatus.Graded ? s.Feedback : null,
                s.Status == SubmissionStatus.Graded ? s.GradedAt : null,
                s.Attachments
                    .Where(att => !att.IsDeleted)
                    .OrderBy(att => att.CreatedAt)
                    .Select(att => new StudentSubmissionAttachmentDto(
                        att.Id,
                        att.OriginalFileName,
                        att.SizeBytes,
                        "/api/v1/files/" + att.FileKey,
                        att.CreatedAt))
                    .ToList()))
            .ToListAsync(ct);

        return Result.Success<IReadOnlyList<StudentSubmissionDetailDto>>(attempts);
    }

    private async Task<Error?> EnsureCohortAccessAsync(
        Guid studentId,
        Guid cohortId,
        CancellationToken ct)
    {
        var decision = await accessService.CheckAsync(studentId, cohortId, ct);
        return decision switch
        {
            AccessDecision.Allowed => null,
            AccessDecision.DeniedOverdue => Error.Forbidden("Access.PaymentOverdue", "Enrollment payment is overdue."),
            AccessDecision.DeniedStatus => Error.Forbidden("Access.NotActive", "Enrollment is not active."),
            AccessDecision.NotEnrolled => Error.Forbidden("Access.NotEnrolled", "Student is not enrolled in this cohort."),
            _ => Error.Forbidden("Access.Forbidden", "Access denied.")
        };
    }
}

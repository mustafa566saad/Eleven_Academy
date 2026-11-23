using Eleven.Application.Me.Assignments.DTOs;
using Eleven.Domain.Enums;

namespace Eleven.Application.Submissions.DTOs;

public sealed record InstructorSubmissionDetailDto(
    Guid Id,
    Guid AssignmentId,
    Guid CohortId,
    Guid StudentId,
    string StudentDisplayName,
    int AttemptNumber,
    SubmissionStatus Status,
    string? ResponseText,
    DateTimeOffset? SubmittedAt,
    bool IsLate,
    decimal? Score,
    decimal? PenaltyPercent,
    decimal? FinalScore,
    string? Feedback,
    DateTimeOffset? GradedAt,
    string? GradedBy,
    IReadOnlyList<StudentSubmissionAttachmentDto> Attachments,
    IReadOnlyList<InstructorEarlierAttemptDto> EarlierAttempts);

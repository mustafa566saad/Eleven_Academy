using Eleven.Domain.Enums;

namespace Eleven.Application.Me.Assignments.DTOs;

public sealed record StudentSubmissionDetailDto(
    Guid Id,
    Guid AssignmentId,
    Guid CohortId,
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
    IReadOnlyList<StudentSubmissionAttachmentDto> Attachments);

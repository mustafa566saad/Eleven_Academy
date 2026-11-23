using Eleven.Domain.Enums;

namespace Eleven.Application.Submissions.DTOs;

public sealed record InstructorSubmissionSummaryDto(
    Guid Id,
    Guid AssignmentId,
    Guid StudentId,
    string StudentDisplayName,
    int AttemptNumber,
    DateTimeOffset? SubmittedAt,
    bool IsLate,
    SubmissionStatus Status,
    decimal? Score,
    decimal? PenaltyPercent,
    decimal? FinalScore,
    DateTimeOffset? GradedAt);

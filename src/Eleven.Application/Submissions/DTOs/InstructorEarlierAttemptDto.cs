using Eleven.Domain.Enums;

namespace Eleven.Application.Submissions.DTOs;

public sealed record InstructorEarlierAttemptDto(
    Guid Id,
    int AttemptNumber,
    DateTimeOffset? SubmittedAt,
    bool IsLate,
    SubmissionStatus Status,
    decimal? Score,
    decimal? PenaltyPercent,
    decimal? FinalScore,
    DateTimeOffset? GradedAt);

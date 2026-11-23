using Eleven.Domain.Enums;

namespace Eleven.Application.Me.Assignments.DTOs;

public sealed record StudentLatestSubmissionDto(
    Guid Id,
    int AttemptNumber,
    DateTimeOffset? SubmittedAt,
    bool IsLate,
    SubmissionStatus Status,
    decimal? FinalScore,
    int AttemptsUsed,
    int? MaxAttempts,
    bool CanResubmit);

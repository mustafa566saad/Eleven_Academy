using Eleven.Domain.Assignments;

namespace Eleven.Application.Assignments.DTOs;

public sealed record AssignmentDetailDto(
    Guid Id,
    Guid CohortId,
    string Title,
    string Description,
    DateTimeOffset DueDate,
    decimal MaxScore,
    LatePolicy LatePolicy,
    decimal PenaltyPercentPerDay,
    decimal MaxPenaltyPercent,
    int? MaxAttempts,
    string? CreatedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    IReadOnlyList<AssignmentAttachmentDto> Attachments);

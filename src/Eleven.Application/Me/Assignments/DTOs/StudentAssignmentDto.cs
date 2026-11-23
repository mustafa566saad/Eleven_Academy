using Eleven.Application.Assignments.DTOs;

namespace Eleven.Application.Me.Assignments.DTOs;

public sealed record StudentAssignmentDto(
    Guid Id,
    Guid CohortId,
    string Title,
    string Description,
    DateTimeOffset DueDate,
    decimal MaxScore,
    int? MaxAttempts,
    StudentAssignmentLatePolicyDto LatePolicy,
    IReadOnlyList<AssignmentAttachmentDto> Attachments,
    StudentLatestSubmissionDto? MySubmission);

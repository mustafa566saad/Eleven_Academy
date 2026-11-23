namespace Eleven.Application.Assignments.DTOs;

public sealed record AssignmentAttachmentDto(
    Guid Id,
    string OriginalFileName,
    long SizeBytes,
    string FileUrl,
    DateTimeOffset CreatedAt);

namespace Eleven.Application.Me.Assignments.DTOs;

public sealed record StudentSubmissionAttachmentDto(
    Guid Id,
    string OriginalFileName,
    long SizeBytes,
    string FileUrl,
    DateTimeOffset CreatedAt);

using Eleven.Domain.Enums;

namespace Eleven.Application.Materials.DTOs;

public sealed record MaterialDto(
    Guid Id,
    Guid CohortId,
    string Title,
    string? Description,
    MaterialType Type,
    string OriginalFileName,
    long SizeBytes,
    int DisplayOrder,
    string FileUrl,
    string? UploadedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

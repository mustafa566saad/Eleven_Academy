using Eleven.Domain.Enums;

namespace Eleven.Application.Me.Cohorts.DTOs;

public sealed record StudentMaterialDto(
    Guid Id,
    string Title,
    string? Description,
    MaterialType Type,
    string FileName,
    long SizeBytes,
    string Url,
    DateTimeOffset CreatedAt);

using Eleven.Application.Materials.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Enums;

namespace Eleven.Application.Common.Interfaces;

public interface IMaterialService
{
    Task<Result<MaterialDto>> CreateAsync(
        Guid cohortId,
        string title,
        string? description,
        MaterialType type,
        Stream fileStream,
        string fileName,
        CancellationToken ct = default);

    Task<Result<PagedResult<MaterialDto>>> GetByCohortAsync(
        Guid cohortId,
        int page,
        int pageSize,
        CancellationToken ct = default);

    Task<Result<MaterialDto>> UpdateMetadataAsync(
        Guid id,
        string title,
        string? description,
        MaterialType type,
        int displayOrder,
        CancellationToken ct = default);

    Task<Result> DeleteAsync(
        Guid id,
        CancellationToken ct = default);
}

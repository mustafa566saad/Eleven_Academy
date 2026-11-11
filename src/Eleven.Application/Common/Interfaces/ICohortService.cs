using Eleven.Application.Cohorts.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Enums;

namespace Eleven.Application.Common.Interfaces;

public interface ICohortService
{
    Task<Result<PagedResult<CohortDto>>> GetAdminCohortsAsync(
        Guid? courseId,
        CohortStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result<CohortDto>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Result<CohortDto>> CreateAsync(
        Guid courseId,
        string code,
        DateOnly startDate,
        DateOnly endDate,
        int? capacity,
        CohortStatus status,
        string? location,
        string? notes,
        CancellationToken cancellationToken = default);

    Task<Result<CohortDto>> UpdateAsync(
        Guid id,
        Guid courseId,
        string code,
        DateOnly startDate,
        DateOnly endDate,
        int? capacity,
        CohortStatus status,
        string? location,
        string? notes,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default);
}

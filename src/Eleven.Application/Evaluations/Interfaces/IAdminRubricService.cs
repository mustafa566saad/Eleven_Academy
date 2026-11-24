using Eleven.Application.Evaluations.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Evaluations.Interfaces;

public interface IAdminRubricService
{
    Task<Result<IReadOnlyList<RubricResponse>>> GetByCourseAsync(
        Guid courseId,
        bool? isActive = null,
        CancellationToken ct = default);

    Task<Result<RubricResponse>> GetByIdAsync(
        Guid id,
        CancellationToken ct = default);

    Task<Result<RubricResponse>> CreateAsync(
        Guid courseId,
        CreateRubricRequest request,
        CancellationToken ct = default);

    Task<Result<RubricResponse>> UpdateAsync(
        Guid id,
        UpdateRubricRequest request,
        CancellationToken ct = default);

    Task<Result> DeleteAsync(
        Guid id,
        CancellationToken ct = default);
}

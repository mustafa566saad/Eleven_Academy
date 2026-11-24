using Eleven.Application.Evaluations.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Evaluations.Interfaces;

public interface IAdminCriterionService
{
    Task<Result<IReadOnlyList<CriterionResponse>>> GetByRubricAsync(
        Guid rubricId,
        CancellationToken ct = default);

    Task<Result<CriterionResponse>> GetByIdAsync(
        Guid id,
        CancellationToken ct = default);

    Task<Result<CriterionResponse>> CreateAsync(
        Guid rubricId,
        CreateCriterionRequest request,
        CancellationToken ct = default);

    Task<Result<CriterionResponse>> UpdateAsync(
        Guid id,
        UpdateCriterionRequest request,
        CancellationToken ct = default);

    Task<Result> DeleteAsync(
        Guid id,
        CancellationToken ct = default);

    Task<Result<IReadOnlyList<CriterionResponse>>> ReorderAsync(
        Guid rubricId,
        ReorderCriteriaRequest request,
        CancellationToken ct = default);
}

using Eleven.Application.Evaluations.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Evaluations.Interfaces;

public interface IUpdateEvaluationService
{
    Task<Result<EvaluationDetailResponse>> UpdateAsync(
        Guid id,
        UpdateEvaluationRequest request,
        CancellationToken ct = default);
}

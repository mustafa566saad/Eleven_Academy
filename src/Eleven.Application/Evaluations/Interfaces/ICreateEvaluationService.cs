using Eleven.Application.Evaluations.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Evaluations.Interfaces;

public interface ICreateEvaluationService
{
    Task<Result<EvaluationDetailResponse>> CreateAsync(
        CreateEvaluationRequest request,
        CancellationToken ct = default);
}

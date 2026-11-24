using Eleven.Application.Evaluations.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Evaluations.Interfaces;

public interface IInstructorEvaluationReadService
{
    Task<Result<PagedResult<InstructorEvaluationListItemDto>>> GetCohortEvaluationsAsync(
        Guid cohortId,
        InstructorEvaluationsQuery query,
        CancellationToken ct = default);

    Task<Result<EvaluationDetailResponse>> GetByIdAsync(
        Guid id,
        CancellationToken ct = default);
}

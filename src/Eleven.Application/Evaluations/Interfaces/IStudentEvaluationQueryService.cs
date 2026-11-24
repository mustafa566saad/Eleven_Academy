using Eleven.Application.Evaluations.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Evaluations.Interfaces;

public interface IStudentEvaluationQueryService
{
    Task<Result<PagedResult<StudentEvaluationListItemDto>>> GetMyEvaluationsAsync(
        StudentEvaluationsQuery query,
        CancellationToken ct = default);

    Task<Result<StudentEvaluationDetailDto>> GetMyEvaluationByIdAsync(
        Guid id,
        CancellationToken ct = default);
}

using Eleven.Application.Evaluations.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Evaluations.Interfaces;

public interface IInstructorEvaluationLookupService
{
    Task<Result<IReadOnlyList<CohortRubricLookupDto>>> GetCohortRubricsAsync(
        Guid cohortId,
        CancellationToken ct = default);

    Task<Result<IReadOnlyList<CohortEvaluableStudentDto>>> GetEvaluableStudentsAsync(
        Guid cohortId,
        CancellationToken ct = default);
}

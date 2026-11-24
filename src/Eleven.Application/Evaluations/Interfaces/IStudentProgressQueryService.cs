using Eleven.Application.Evaluations.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Evaluations.Interfaces;

public interface IStudentProgressQueryService
{
    Task<Result<EvaluationProgressResponse>> GetMyProgressAsync(
        EvaluationProgressQuery query,
        CancellationToken ct = default);
}

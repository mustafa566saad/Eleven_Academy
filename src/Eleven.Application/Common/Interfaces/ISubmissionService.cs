using Eleven.Application.Me.Assignments.DTOs;
using Eleven.Application.Submissions.Submit;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

public interface ISubmissionService
{
    Task<Result<StudentSubmissionDetailDto>> SubmitAsync(
        Guid assignmentId,
        SubmitSubmissionRequest request,
        CancellationToken ct = default);
}

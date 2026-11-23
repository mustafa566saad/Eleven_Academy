using Eleven.Application.Me.Assignments.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

public interface IStudentAssignmentQueryService
{
    Task<Result<PagedResult<StudentAssignmentDto>>> GetCohortAssignmentsAsync(
        Guid cohortId,
        int page,
        int pageSize,
        CancellationToken ct = default);

    Task<Result<StudentSubmissionDetailDto>> GetSubmissionByIdAsync(
        Guid submissionId,
        CancellationToken ct = default);

    Task<Result<IReadOnlyList<StudentSubmissionDetailDto>>> GetAssignmentSubmissionsAsync(
        Guid assignmentId,
        CancellationToken ct = default);
}

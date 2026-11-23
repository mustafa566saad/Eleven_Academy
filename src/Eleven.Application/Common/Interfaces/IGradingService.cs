using Eleven.Application.Submissions.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

public interface IGradingService
{
    Task<Result<PagedResult<InstructorSubmissionSummaryDto>>> GetByAssignmentAsync(
        Guid assignmentId,
        bool? graded,
        bool? late,
        string? attempts,
        int page,
        int pageSize,
        CancellationToken ct = default);

    Task<Result<InstructorSubmissionDetailDto>> GetByIdAsync(
        Guid submissionId,
        CancellationToken ct = default);

    Task<Result<InstructorSubmissionDetailDto>> GradeAsync(
        Guid submissionId,
        decimal score,
        string? feedback,
        CancellationToken ct = default);
}

using Eleven.Application.Assignments.DTOs;
using Eleven.Domain.Assignments;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

public interface IAssignmentService
{
    Task<Result<AssignmentDetailDto>> CreateAsync(
        Guid cohortId,
        string title,
        string description,
        DateTimeOffset dueDate,
        decimal maxScore,
        LatePolicy latePolicy,
        decimal penaltyPercentPerDay,
        decimal maxPenaltyPercent,
        int? maxAttempts,
        CancellationToken ct = default);

    Task<Result<PagedResult<AssignmentSummaryDto>>> GetByCohortAsync(
        Guid cohortId,
        string? filter,
        int page,
        int pageSize,
        CancellationToken ct = default);

    Task<Result<AssignmentDetailDto>> GetByIdAsync(
        Guid id,
        CancellationToken ct = default);

    Task<Result<AssignmentDetailDto>> UpdateAsync(
        Guid id,
        string title,
        string description,
        DateTimeOffset dueDate,
        decimal maxScore,
        LatePolicy latePolicy,
        decimal penaltyPercentPerDay,
        decimal maxPenaltyPercent,
        int? maxAttempts,
        CancellationToken ct = default);

    Task<Result> DeleteAsync(
        Guid id,
        CancellationToken ct = default);
}

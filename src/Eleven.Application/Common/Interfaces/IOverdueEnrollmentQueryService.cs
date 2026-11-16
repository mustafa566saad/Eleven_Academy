using Eleven.Application.Enrollments.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

public interface IOverdueEnrollmentQueryService
{
    Task<Result<PagedResult<OverdueEnrollmentDto>>> GetOverdueEnrollmentsAsync(
        Guid? cohortId,
        Guid? studentId,
        bool? exceedsGrace,
        int? minDaysOverdue,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);
}

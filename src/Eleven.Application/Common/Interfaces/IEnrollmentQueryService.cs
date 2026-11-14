using Eleven.Application.Enrollments.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Enrollments;

namespace Eleven.Application.Common.Interfaces;

public interface IEnrollmentQueryService
{
    Task<Result<PagedResult<AdminEnrollmentSummaryDto>>> GetAdminEnrollmentsAsync(
        Guid? studentId,
        Guid? cohortId,
        EnrollmentStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result<EnrollmentDetailDto>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Result<EnrollmentInstallmentsDto>> GetInstallmentsAsync(
        Guid enrollmentId,
        CancellationToken cancellationToken = default);
}

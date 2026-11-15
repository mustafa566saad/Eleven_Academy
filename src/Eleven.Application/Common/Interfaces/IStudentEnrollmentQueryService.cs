using Eleven.Application.Me.Enrollments.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

public interface IStudentEnrollmentQueryService
{
    Task<Result<IReadOnlyList<StudentEnrollmentDto>>> GetMyEnrollmentsAsync(
        CancellationToken cancellationToken = default);

    Task<Result<StudentEnrollmentInstallmentsDto>> GetMyEnrollmentInstallmentsAsync(
        Guid enrollmentId,
        CancellationToken cancellationToken = default);

    Task<Result<PagedResult<StudentPaymentDto>>> GetMyPaymentsAsync(
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);
}

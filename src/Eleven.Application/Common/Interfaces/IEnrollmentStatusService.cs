using Eleven.Application.Enrollments.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Enrollments;

namespace Eleven.Application.Common.Interfaces;

public interface IEnrollmentStatusService
{
    Task<Result<EnrollmentDetailDto>> ChangeStatusAsync(
        Guid enrollmentId,
        EnrollmentAction action,
        string? reason = null,
        CancellationToken cancellationToken = default);
}

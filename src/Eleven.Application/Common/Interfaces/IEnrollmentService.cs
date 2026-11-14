using Eleven.Application.Enrollments.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

/// <summary>
/// Service governing enrollment operations.
/// </summary>
public interface IEnrollmentService
{
    Task<Result<EnrollmentDetailDto>> CreateAsync(
        CreateEnrollmentRequest request,
        CancellationToken cancellationToken = default);
}


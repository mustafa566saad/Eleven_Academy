using Eleven.Domain.Enrollments;

namespace Eleven.Application.Common.Interfaces;

public interface IEnrollmentAccessService
{
    Task<AccessDecision> CheckAsync(Guid studentId, Guid cohortId, CancellationToken cancellationToken = default);
}

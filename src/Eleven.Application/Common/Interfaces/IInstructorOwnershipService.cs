using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

/// <summary>
/// Verifies whether a user is an active instructor assigned to a cohort's course
/// or holds the administrative bypass permission.
/// </summary>
public interface IInstructorOwnershipService
{
    Task<bool> IsInstructorOfCohortAsync(Guid userId, Guid cohortId, CancellationToken ct = default);

    Task<Result> EnsureCanManageCohortAsync(Guid cohortId, CancellationToken ct = default);
}

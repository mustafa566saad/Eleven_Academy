using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

/// <summary>
/// Manages the 1-to-1 link between an Instructor profile and an ApplicationUser account.
/// </summary>
public interface IInstructorUserLinkService
{
    Task<Result> LinkAsync(Guid instructorId, Guid userId, CancellationToken ct = default);

    Task<Result> UnlinkAsync(Guid instructorId, CancellationToken ct = default);
}

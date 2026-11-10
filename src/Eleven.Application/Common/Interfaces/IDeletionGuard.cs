using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

/// <summary>
/// Pre-deletion guard pattern to protect entities from deletion when active dependencies exist.
/// </summary>
/// <typeparam name="TEntity">The target entity type being guarded.</typeparam>
public interface IDeletionGuard<TEntity>
{
    /// <summary>
    /// Evaluates whether the entity identified by <paramref name="id"/> can be safely deleted.
    /// Returns <see cref="Result.Success"/> if deletion is permitted, or a failure result (e.g. 409 Conflict) describing the blocking dependency.
    /// </summary>
    Task<Result> CanDeleteAsync(Guid id, CancellationToken cancellationToken = default);
}

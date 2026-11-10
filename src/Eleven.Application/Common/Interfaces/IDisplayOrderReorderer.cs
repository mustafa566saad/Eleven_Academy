using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

/// <summary>
/// Reusable helper service for validating and persisting display order across scoped entity collections.
/// </summary>
public interface IDisplayOrderReorderer
{
    /// <summary>
    /// Atomically reorders a scoped collection of entities ensuring the provided IDs match the scope exactly.
    /// </summary>
    /// <typeparam name="TEntity">Entity type implementing <see cref="IHasDisplayOrder"/>.</typeparam>
    /// <param name="scope">The scoped query representing all items that participate in this reordering.</param>
    /// <param name="orderedIds">The exact set of entity IDs in their target order.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A successful result or a validation error detailing missing, extra, or duplicate IDs.</returns>
    Task<Result> ReorderAsync<TEntity>(
        IQueryable<TEntity> scope,
        IReadOnlyList<Guid> orderedIds,
        CancellationToken cancellationToken = default)
        where TEntity : class, IHasDisplayOrder;

    /// <summary>
    /// Computes the next display order (max + 1) for a new entity within the given scope.
    /// </summary>
    /// <typeparam name="TEntity">Entity type implementing <see cref="IHasDisplayOrder"/>.</typeparam>
    /// <param name="scope">The scoped query representing the existing items.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<int> GetNextOrderAsync<TEntity>(
        IQueryable<TEntity> scope,
        CancellationToken cancellationToken = default)
        where TEntity : class, IHasDisplayOrder;
}

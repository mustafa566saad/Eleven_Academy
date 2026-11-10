using System.Data;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Common;

/// <summary>
/// Generic scoped reorder helper implementing Pattern 2.
/// Validates that supplied IDs match the scoped collection exactly and persists updated display orders within a RepeatableRead transaction.
/// </summary>
public class DisplayOrderReorderer : IDisplayOrderReorderer
{
    private readonly DbContext _dbContext;

    public DisplayOrderReorderer(ElevenDbContext dbContext)
        : this((DbContext)dbContext)
    {
    }

    public DisplayOrderReorderer(DbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    public async Task<Result> ReorderAsync<TEntity>(
        IQueryable<TEntity> scope,
        IReadOnlyList<Guid> orderedIds,
        CancellationToken cancellationToken = default)
        where TEntity : class, IHasDisplayOrder
    {
        if (orderedIds is null)
        {
            return Result.Failure(Error.Validation("Reorder.NullIds", "Ordered IDs list cannot be null."));
        }

        // 1. Validate for duplicates in the supplied IDs
        var distinctIds = new HashSet<Guid>();
        foreach (var id in orderedIds)
        {
            if (!distinctIds.Add(id))
            {
                return Result.Failure(Error.Validation("Reorder.DuplicateIds", $"Duplicate ID '{id}' was supplied in the reorder list."));
            }
        }

        // 2. Load the entities currently in the requested scope
        var existingEntities = await scope.ToListAsync(cancellationToken);
        var existingMap = existingEntities.ToDictionary(e => e.Id);

        // 3. Validate exact set match: no missing, no extra
        if (orderedIds.Count != existingEntities.Count)
        {
            if (orderedIds.Count < existingEntities.Count)
            {
                var missingCount = existingEntities.Count - orderedIds.Count;
                return Result.Failure(Error.Validation("Reorder.MissingIds", $"Reorder list is missing {missingCount} item(s) present in the current scope."));
            }
            else
            {
                var extraCount = orderedIds.Count - existingEntities.Count;
                return Result.Failure(Error.Validation("Reorder.ExtraIds", $"Reorder list contains {extraCount} extra ID(s) not in the current scope."));
            }
        }

        foreach (var id in orderedIds)
        {
            if (!existingMap.ContainsKey(id))
            {
                return Result.Failure(Error.Validation("Reorder.ExtraIds", $"ID '{id}' does not exist within the target scope."));
            }
        }

        // 4. Update display orders (1-based ascending)
        for (int i = 0; i < orderedIds.Count; i++)
        {
            existingMap[orderedIds[i]].DisplayOrder = i + 1;
        }

        // 5. Persist inside RepeatableRead transaction where supported
        if (_dbContext.Database.IsRelational())
        {
            var executionStrategy = _dbContext.Database.CreateExecutionStrategy();
            await executionStrategy.ExecuteAsync(async () =>
            {
                await using var transaction = await _dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.RepeatableRead, cancellationToken);
                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            });
        }
        else
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }

    public async Task<int> GetNextOrderAsync<TEntity>(
        IQueryable<TEntity> scope,
        CancellationToken cancellationToken = default)
        where TEntity : class, IHasDisplayOrder
    {
        var maxOrder = await scope.MaxAsync(x => (int?)x.DisplayOrder, cancellationToken) ?? 0;
        return maxOrder + 1;
    }
}

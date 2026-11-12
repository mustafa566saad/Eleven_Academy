using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog;

/// <summary>
/// Deletion guard ensuring a cohort cannot be deleted while it still has active sessions.
/// </summary>
public class CohortHasSessionsGuard(ElevenDbContext dbContext) : IDeletionGuard<Cohort>
{
    public async Task<Result> CanDeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var hasSessions = await dbContext.Sessions
            .AnyAsync(s => s.CohortId == id, cancellationToken);

        if (hasSessions)
        {
            return Result.Failure(
                Error.Conflict(
                    "Cohort.HasSessions",
                    $"Cannot delete cohort with ID '{id}' because it has active sessions."));
        }

        return Result.Success();
    }
}

using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog;

/// <summary>
/// Deletion guard ensuring a cohort cannot be deleted while it has active enrollments.
/// </summary>
public class CohortHasEnrollmentsGuard(ElevenDbContext dbContext) : IDeletionGuard<Cohort>
{
    public async Task<Result> CanDeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var hasEnrollments = await dbContext.Cohorts
            .AnyAsync(c => c.Id == id && c.EnrolledCount > 0, cancellationToken);

        if (hasEnrollments)
        {
            return Result.Failure(
                Error.Conflict(
                    "Cohort.HasEnrollments",
                    $"Cannot delete cohort with ID '{id}' because it has active enrollments."));
        }

        return Result.Success();
    }
}

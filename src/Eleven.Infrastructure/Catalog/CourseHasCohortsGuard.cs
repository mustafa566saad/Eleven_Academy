using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog;

/// <summary>
/// Deletion guard ensuring a course cannot be deleted while it has active cohorts.
/// </summary>
public class CourseHasCohortsGuard(ElevenDbContext dbContext) : IDeletionGuard<Course>
{
    public async Task<Result> CanDeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var hasCohorts = await dbContext.Cohorts
            .AnyAsync(c => c.CourseId == id, cancellationToken);

        if (hasCohorts)
        {
            return Result.Failure(
                Error.Conflict(
                    "Course.HasCohorts",
                    $"Cannot delete course with ID '{id}' because it has active cohorts."));
        }

        return Result.Success();
    }
}

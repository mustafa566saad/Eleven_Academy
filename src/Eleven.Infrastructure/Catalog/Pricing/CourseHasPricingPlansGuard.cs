using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Pricing;

/// <summary>
/// Deletion guard ensuring a course cannot be deleted while it has active pricing plans.
/// </summary>
public class CourseHasPricingPlansGuard(ElevenDbContext dbContext) : IDeletionGuard<Course>
{
    public async Task<Result> CanDeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var hasPlans = await dbContext.PricingPlans
            .AnyAsync(p => p.CourseId == id, cancellationToken);

        if (hasPlans)
        {
            return Result.Failure(
                Error.Conflict(
                    "Course.HasPricingPlans",
                    $"Cannot delete course with ID '{id}' because it has active pricing plans."));
        }

        return Result.Success();
    }
}

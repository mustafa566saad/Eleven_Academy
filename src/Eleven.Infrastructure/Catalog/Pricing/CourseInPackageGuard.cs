using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Pricing;

/// <summary>
/// Deletion guard ensuring a course cannot be deleted while it belongs to an active package.
/// </summary>
public class CourseInPackageGuard(ElevenDbContext dbContext) : IDeletionGuard<Course>
{
    public async Task<Result> CanDeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var inActivePackage = await dbContext.PackageCourses
            .AnyAsync(pc => pc.CourseId == id && pc.Package != null && pc.Package.IsActive, cancellationToken);

        if (inActivePackage)
        {
            return Result.Failure(
                Error.Conflict(
                    "Course.InPackage",
                    $"Cannot delete course with ID '{id}' because it belongs to an active package."));
        }

        return Result.Success();
    }
}

using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Assignments;

/// <summary>
/// Checks cohort ownership for instructors via CourseInstructor assignments,
/// allowing bypass for users with the <see cref="Permissions.CohortsAccessAny"/> permission.
/// </summary>
public class InstructorOwnershipService(
    ElevenDbContext dbContext,
    ICurrentUserService currentUserService) : IInstructorOwnershipService
{
    public async Task<bool> IsInstructorOfCohortAsync(
        Guid userId,
        Guid cohortId,
        CancellationToken ct = default)
    {
        if (userId == Guid.Empty || cohortId == Guid.Empty)
        {
            return false;
        }

        return await (
            from c in dbContext.Cohorts.AsNoTracking()
            join ci in dbContext.CourseInstructors.AsNoTracking() on c.CourseId equals ci.CourseId
            join i in dbContext.Instructors.AsNoTracking() on ci.InstructorId equals i.Id
            where c.Id == cohortId
                && !c.IsDeleted
                && i.UserId == userId
                && i.IsActive
                && !i.IsDeleted
            select i.Id
        ).AnyAsync(ct);
    }

    public async Task<Result> EnsureCanManageCohortAsync(
        Guid cohortId,
        CancellationToken ct = default)
    {
        if (currentUserService.HasPermission(Permissions.CohortsAccessAny))
        {
            return Result.Success();
        }

        var userId = currentUserService.UserId;
        if (userId is null)
        {
            return Result.Failure(Error.Forbidden(
                "Access.NotCohortInstructor",
                "You do not have instructor access to this cohort."));
        }

        var isInstructor = await IsInstructorOfCohortAsync(userId.Value, cohortId, ct);
        if (!isInstructor)
        {
            return Result.Failure(Error.Forbidden(
                "Access.NotCohortInstructor",
                "You do not have instructor access to this cohort."));
        }

        return Result.Success();
    }
}

using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Assignments;

/// <summary>
/// Links and unlinks instructor catalog profiles to active user accounts in the Instructor role.
/// </summary>
public class InstructorUserLinkService(ElevenDbContext dbContext) : IInstructorUserLinkService
{
    public async Task<Result> LinkAsync(
        Guid instructorId,
        Guid userId,
        CancellationToken ct = default)
    {
        if (userId == Guid.Empty)
        {
            return Result.Failure(Error.Validation("User.InvalidId", "UserId must be a valid non-empty identifier."));
        }

        var instructor = await dbContext.Instructors
            .FirstOrDefaultAsync(i => i.Id == instructorId && !i.IsDeleted, ct);

        if (instructor is null)
        {
            return Result.Failure(Error.NotFound("Instructor.NotFound", $"Instructor '{instructorId}' was not found."));
        }

        if (instructor.UserId is not null && instructor.UserId != userId)
        {
            return Result.Failure(Error.Conflict(
                "Instructor.AlreadyLinked",
                "This instructor profile is already linked to another user. Unlink it first."));
        }

        var user = await dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId && !u.IsDeleted, ct);

        if (user is null)
        {
            return Result.Failure(Error.NotFound("User.NotFound", $"User '{userId}' was not found."));
        }

        if (!user.IsActive)
        {
            return Result.Failure(Error.Validation(
                "User.Inactive",
                "Cannot link an inactive user account to an instructor profile."));
        }

        var instructorRoleNormalized = Roles.Instructor.ToUpperInvariant();
        var isInInstructorRole = await (
            from ur in dbContext.UserRoles.AsNoTracking()
            join r in dbContext.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where ur.UserId == userId
                && (r.NormalizedName == instructorRoleNormalized || r.Name == Roles.Instructor)
            select ur.RoleId
        ).AnyAsync(ct);

        if (!isInInstructorRole)
        {
            return Result.Failure(Error.Validation(
                "User.NotInstructorRole",
                "Only users in the Instructor role can be linked to an instructor profile."));
        }

        var linkedToAnotherInstructor = await dbContext.Instructors
            .AsNoTracking()
            .AnyAsync(i => i.UserId == userId && i.Id != instructorId && !i.IsDeleted, ct);

        if (linkedToAnotherInstructor)
        {
            return Result.Failure(Error.Conflict(
                "Instructor.UserAlreadyLinked",
                "This user is already linked to another instructor profile."));
        }

        if (instructor.UserId == userId)
        {
            return Result.Success();
        }

        instructor.UserId = userId;

        try
        {
            await dbContext.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Result.Failure(Error.Conflict(
                "Instructor.UserAlreadyLinked",
                "This user is already linked to another instructor profile."));
        }

        return Result.Success();
    }

    public async Task<Result> UnlinkAsync(
        Guid instructorId,
        CancellationToken ct = default)
    {
        var instructor = await dbContext.Instructors
            .FirstOrDefaultAsync(i => i.Id == instructorId && !i.IsDeleted, ct);

        if (instructor is null)
        {
            return Result.Failure(Error.NotFound("Instructor.NotFound", $"Instructor '{instructorId}' was not found."));
        }

        if (instructor.UserId is not null)
        {
            instructor.UserId = null;
            await dbContext.SaveChangesAsync(ct);
        }

        return Result.Success();
    }
}

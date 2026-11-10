using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog;

/// <summary>
/// Deletion guard ensuring an instructor cannot be deleted while assigned to any course.
/// </summary>
public class InstructorAssignedToCoursesGuard(ElevenDbContext dbContext) : IDeletionGuard<Instructor>
{
    public async Task<Result> CanDeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var isAssigned = await dbContext.CourseInstructors
            .AnyAsync(ci => ci.InstructorId == id, cancellationToken);

        if (isAssigned)
        {
            return Result.Failure(
                Error.Conflict(
                    "Instructor.AssignedToCourses",
                    $"Cannot delete instructor with ID '{id}' because they are currently assigned to one or more courses."));
        }

        return Result.Success();
    }
}


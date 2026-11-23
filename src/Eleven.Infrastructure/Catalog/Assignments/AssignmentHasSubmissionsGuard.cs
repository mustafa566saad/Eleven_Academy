using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Assignments;

public class AssignmentHasSubmissionsGuard(ElevenDbContext dbContext) : IDeletionGuard<Assignment>
{
    public async Task<Result> CanDeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var hasSubmissions = await dbContext.Submissions
            .AsNoTracking()
            .AnyAsync(s => s.AssignmentId == id && !s.IsDeleted, cancellationToken);

        if (hasSubmissions)
        {
            return Result.Failure(Error.Conflict(
                "Assignment.HasSubmissions",
                "Cannot delete an assignment that already has student submissions."));
        }

        return Result.Success();
    }
}

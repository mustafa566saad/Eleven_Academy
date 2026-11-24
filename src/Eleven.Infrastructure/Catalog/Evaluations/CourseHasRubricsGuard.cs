using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Domain.Evaluations;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Evaluations;

public sealed class CourseHasRubricsGuard(ElevenDbContext dbContext) : IDeletionGuard<Course>
{
    public async Task<Result> CanDeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var hasRubrics = await dbContext.EvaluationRubrics
            .AsNoTracking()
            .AnyAsync(r => r.CourseId == id, cancellationToken);

        if (hasRubrics)
        {
            return Result.Failure(
                Error.Conflict(
                    EvaluationErrors.CourseHasRubrics,
                    $"Cannot delete course with ID '{id}' because it has evaluation rubrics."));
        }

        return Result.Success();
    }
}

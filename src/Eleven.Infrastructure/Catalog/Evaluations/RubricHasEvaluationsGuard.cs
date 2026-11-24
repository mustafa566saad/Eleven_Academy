using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Domain.Evaluations;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Evaluations;

public sealed class RubricHasEvaluationsGuard(ElevenDbContext dbContext) : IDeletionGuard<EvaluationRubric>
{
    public async Task<Result> CanDeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var hasEvaluations = await dbContext.Evaluations
            .AsNoTracking()
            .AnyAsync(e => e.RubricId == id, cancellationToken);

        if (hasEvaluations)
        {
            return Result.Failure(
                Error.Conflict(
                    EvaluationErrors.RubricHasEvaluations,
                    $"Cannot delete rubric with ID '{id}' because it has evaluations."));
        }

        return Result.Success();
    }
}

using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Domain.Evaluations;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Evaluations;

public sealed class CriterionHasScoresGuard(ElevenDbContext dbContext) : IDeletionGuard<EvaluationCriterion>
{
    public async Task<Result> CanDeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var hasScores = await dbContext.EvaluationScores
            .AsNoTracking()
            .AnyAsync(s => s.CriterionId == id && !s.Evaluation.IsDeleted, cancellationToken);

        if (hasScores)
        {
            return Result.Failure(
                Error.Conflict(
                    EvaluationErrors.CriterionHasScores,
                    $"Cannot delete criterion with ID '{id}' because it has recorded evaluation scores."));
        }

        return Result.Success();
    }
}

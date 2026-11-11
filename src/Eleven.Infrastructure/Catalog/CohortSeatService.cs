using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Catalog;
using Eleven.Domain.Common;
using Eleven.Domain.Enums;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Eleven.Infrastructure.Catalog;

/// <summary>
/// Service managing atomic cohort seat reservations and releases using conditional database updates.
/// NOTE: Methods do not call SaveChangesAsync and do not initiate their own database transactions.
/// They execute atomic SQL operations directly against the database via ExecuteUpdateAsync and are
/// designed to participate in the caller's active transaction scope.
/// </summary>
public class CohortSeatService : ICohortSeatService
{
    private readonly ElevenDbContext _dbContext;
    private readonly ILogger<CohortSeatService> _logger;

    public CohortSeatService(
        ElevenDbContext dbContext,
        ILogger<CohortSeatService> logger)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public async Task<Result> ReserveSeatAsync(Guid cohortId, CancellationToken cancellationToken = default)
    {
        // Atomic conditional increment: only updates if cohort is Open and has capacity
        var rowsAffected = await _dbContext.Cohorts
            .Where(c => c.Id == cohortId
                     && c.Status == CohortStatus.Open
                     && (!c.Capacity.HasValue || c.EnrolledCount < c.Capacity.Value))
            .ExecuteUpdateAsync(
                s => s.SetProperty(c => c.EnrolledCount, c => c.EnrolledCount + 1),
                cancellationToken);

        if (rowsAffected > 0)
        {
            _logger.LogDebug("Atomically reserved seat for cohort {CohortId}", cohortId);
            return Result.Success();
        }

        // 0 rows affected: read cohort without tracking to determine exact failure reason via domain rules
        var cohort = await _dbContext.Cohorts
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == cohortId, cancellationToken);

        if (cohort is null)
        {
            return Result.Failure(
                Error.NotFound("Cohort.NotFound", $"Cohort with ID '{cohortId}' was not found."));
        }

        var ruleResult = CohortCapacityRules.CanReserve(cohort.Capacity, cohort.EnrolledCount, cohort.Status);
        if (!ruleResult.IsSuccess)
        {
            return ruleResult;
        }

        // Fallback in case of concurrent transient state
        return Result.Failure(
            Error.Validation("Cohort.AtCapacity", $"Cohort is at full capacity ({cohort.Capacity} seats)."));
    }

    /// <inheritdoc />
    public async Task<Result> ReleaseSeatAsync(Guid cohortId, CancellationToken cancellationToken = default)
    {
        // Atomic conditional decrement: only updates if EnrolledCount > 0
        var rowsAffected = await _dbContext.Cohorts
            .Where(c => c.Id == cohortId && c.EnrolledCount > 0)
            .ExecuteUpdateAsync(
                s => s.SetProperty(c => c.EnrolledCount, c => c.EnrolledCount - 1),
                cancellationToken);

        if (rowsAffected > 0)
        {
            _logger.LogDebug("Atomically released seat for cohort {CohortId}", cohortId);
            return Result.Success();
        }

        // Check if cohort exists or if count was already 0
        var exists = await _dbContext.Cohorts
            .AsNoTracking()
            .AnyAsync(c => c.Id == cohortId, cancellationToken);

        if (!exists)
        {
            return Result.Failure(
                Error.NotFound("Cohort.NotFound", $"Cohort with ID '{cohortId}' was not found."));
        }

        return Result.Failure(
            Error.Validation("Cohort.NoSeatsToRelease", "No enrolled seats available to release for this cohort."));
    }
}

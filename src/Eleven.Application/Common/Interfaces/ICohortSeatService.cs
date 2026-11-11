using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

/// <summary>
/// Service managing atomic cohort seat reservations and releases using conditional database updates.
/// NOTE: Methods do not call SaveChangesAsync and do not initiate their own database transactions.
/// They execute atomic SQL operations directly against the database and are designed to participate
/// in the caller's active transaction scope (e.g., M5's EnrollmentService).
/// </summary>
public interface ICohortSeatService
{
    /// <summary>
    /// Atomically increments the cohort's enrolled seat count if the cohort is open and below capacity.
    /// Does not call SaveChangesAsync and does not start its own transaction.
    /// </summary>
    /// <param name="cohortId">The unique identifier of the cohort.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// Success if seat was reserved;
    /// Failure with "Cohort.NotFound" if cohort does not exist;
    /// Failure with "Cohort.NotOpen" if cohort is not in Open status;
    /// Failure with "Cohort.AtCapacity" if cohort has reached maximum capacity.
    /// </returns>
    Task<Result> ReserveSeatAsync(Guid cohortId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically decrements the cohort's enrolled seat count if greater than zero.
    /// Does not call SaveChangesAsync and does not start its own transaction.
    /// </summary>
    /// <param name="cohortId">The unique identifier of the cohort.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// Success if seat was released;
    /// Failure with "Cohort.NotFound" if cohort does not exist;
    /// Failure with "Cohort.NoSeatsToRelease" if current enrolled count is zero.
    /// </returns>
    Task<Result> ReleaseSeatAsync(Guid cohortId, CancellationToken cancellationToken = default);
}

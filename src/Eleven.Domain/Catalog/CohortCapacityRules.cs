using Eleven.Domain.Common;
using Eleven.Domain.Enums;

namespace Eleven.Domain.Catalog;

/// <summary>
/// Pure static domain business rules governing cohort enrollment capacity and reservation limits.
/// </summary>
public static class CohortCapacityRules
{
    /// <summary>
    /// Determines whether a new seat can be reserved in the given cohort.
    /// </summary>
    /// <param name="capacity">Configured maximum capacity, or null if unlimited.</param>
    /// <param name="enrolled">Current count of active enrollments.</param>
    /// <param name="status">Current cohort lifecycle status.</param>
    /// <returns>
    /// Success if the cohort is Open and below capacity;
    /// Failure with "Cohort.NotOpen" if not Open;
    /// Failure with "Cohort.AtCapacity" if enrolled has reached or exceeded capacity.
    /// </returns>
    public static Result CanReserve(int? capacity, int enrolled, CohortStatus status)
    {
        if (status != CohortStatus.Open)
        {
            return Result.Failure(
                Error.Validation("Cohort.NotOpen", $"Cohort is in status '{status}' and is not open for enrollment."));
        }

        if (capacity.HasValue && enrolled >= capacity.Value)
        {
            return Result.Failure(
                Error.Validation("Cohort.AtCapacity", $"Cohort is at full capacity ({capacity.Value} seats)."));
        }

        return Result.Success();
    }

    /// <summary>
    /// Overload for non-nullable capacity.
    /// </summary>
    public static Result CanReserve(int capacity, int enrolled, CohortStatus status) =>
        CanReserve((int?)capacity, enrolled, status);

    /// <summary>
    /// Validates whether a proposed capacity is valid given the current enrollment count.
    /// Capacity must be at least 1 and cannot be reduced below the current enrolled count.
    /// </summary>
    public static bool IsValidCapacity(int? newCapacity, int enrolled)
    {
        if (!newCapacity.HasValue)
        {
            return true;
        }

        return newCapacity.Value >= 1 && newCapacity.Value >= enrolled;
    }

    /// <summary>
    /// Overload for non-nullable capacity.
    /// </summary>
    public static bool IsValidCapacity(int newCapacity, int enrolled) =>
        IsValidCapacity((int?)newCapacity, enrolled);
}

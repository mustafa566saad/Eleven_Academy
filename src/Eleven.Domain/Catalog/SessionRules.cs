using Eleven.Domain.Common;
using Eleven.Domain.Enums;

namespace Eleven.Domain.Catalog;

/// <summary>
/// Pure static domain business rules governing session constraints, type requirements,
/// scheduling timeframes within cohort boundaries, and display ordering.
/// </summary>
public static class SessionRules
{
    /// <summary>
    /// Validates session time boundaries and type-specific rules (Live URL, InPerson Room, Recorded neither).
    /// </summary>
    public static Result ValidateSession(
        SessionType type,
        string? meetingLink,
        string? room,
        DateTimeOffset startsAt,
        DateTimeOffset endsAt,
        DateOnly cohortStartDate,
        DateOnly cohortEndDate)
    {
        // 1. EndsAt > StartsAt
        if (endsAt <= startsAt)
        {
            return Result.Failure(
                Error.Validation("Session.InvalidTimes", "Session end time must be greater than start time."));
        }

        // 2. Dates within cohort window
        var startDay = DateOnly.FromDateTime(startsAt.UtcDateTime);
        var endDay = DateOnly.FromDateTime(endsAt.UtcDateTime);

        if (startDay < cohortStartDate || endDay > cohortEndDate)
        {
            return Result.Failure(
                Error.Validation(
                    "Session.OutsideCohortWindow",
                    $"Session time window must fall within the cohort dates ({cohortStartDate:yyyy-MM-dd} to {cohortEndDate:yyyy-MM-dd})."));
        }

        // 3. Type-specific rules
        switch (type)
        {
            case SessionType.Live:
                if (string.IsNullOrWhiteSpace(meetingLink) ||
                    !Uri.TryCreate(meetingLink, UriKind.Absolute, out var uri) ||
                    uri.Scheme != Uri.UriSchemeHttps)
                {
                    return Result.Failure(
                        Error.Validation("Session.LiveMeetingLinkRequired", "Live sessions require a valid absolute HTTPS meeting link."));
                }
                break;

            case SessionType.InPerson:
                if (string.IsNullOrWhiteSpace(room))
                {
                    return Result.Failure(
                        Error.Validation("Session.InPersonRoomRequired", "In-person sessions require a designated room or venue."));
                }
                break;

            case SessionType.Recorded:
                if (!string.IsNullOrWhiteSpace(meetingLink) || !string.IsNullOrWhiteSpace(room))
                {
                    return Result.Failure(
                        Error.Validation("Session.RecordedHasNeither", "Recorded sessions cannot have a live meeting link or room."));
                }
                break;
        }

        return Result.Success();
    }

    /// <summary>
    /// Computes next display order given a list of existing session orders in the cohort.
    /// </summary>
    public static int NextDisplayOrder(IEnumerable<int> existingOrders)
    {
        var orders = existingOrders.ToList();
        return orders.Count == 0 ? 1 : orders.Max() + 1;
    }

    /// <summary>
    /// Validates that the requested reorder IDs exactly match the existing session IDs for the cohort.
    /// </summary>
    public static Result ValidateReorder(IReadOnlyList<Guid> currentIds, IReadOnlyList<Guid> requestedIds)
    {
        if (requestedIds.Count != currentIds.Count ||
            requestedIds.Distinct().Count() != requestedIds.Count ||
            !currentIds.All(requestedIds.Contains))
        {
            return Result.Failure(
                Error.Validation("Reorder.InvalidSet", "Reorder request must contain exactly all session IDs for the cohort without duplicates or omissions."));
        }

        return Result.Success();
    }
}

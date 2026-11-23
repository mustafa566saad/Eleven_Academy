namespace Eleven.Domain.Attendance;

public static class RosterRules
{
    public static RosterCheck Check(IReadOnlyCollection<Guid> roster, IReadOnlyList<Guid> submitted)
    {
        ArgumentNullException.ThrowIfNull(roster);
        ArgumentNullException.ThrowIfNull(submitted);

        var rosterSet = new HashSet<Guid>(roster);
        var seen = new HashSet<Guid>(submitted.Count);
        var duplicateSet = new HashSet<Guid>();
        var unknownSet = new HashSet<Guid>();

        var duplicates = new List<Guid>();
        var unknown = new List<Guid>();

        foreach (var id in submitted)
        {
            if (!seen.Add(id) && duplicateSet.Add(id))
            {
                duplicates.Add(id);
            }

            if (!rosterSet.Contains(id) && unknownSet.Add(id))
            {
                unknown.Add(id);
            }
        }

        var missingSet = new HashSet<Guid>();
        var missing = new List<Guid>();
        foreach (var id in roster)
        {
            if (!seen.Contains(id) && missingSet.Add(id))
            {
                missing.Add(id);
            }
        }

        return new RosterCheck(missing, unknown, duplicates);
    }
}

namespace Eleven.Domain.Attendance;

public sealed record RosterCheck(
    IReadOnlyList<Guid> Missing,
    IReadOnlyList<Guid> Unknown,
    IReadOnlyList<Guid> Duplicates);

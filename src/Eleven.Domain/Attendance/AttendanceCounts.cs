namespace Eleven.Domain.Attendance;

public sealed record AttendanceCounts(int Present, int Absent, int Late, int Excused)
{
    public static readonly AttendanceCounts Empty = new(0, 0, 0, 0);

    public int Total => Present + Absent + Late + Excused;

    public static AttendanceCounts Combine(IEnumerable<AttendanceCounts> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        int present = 0, absent = 0, late = 0, excused = 0;
        foreach (var item in items)
        {
            if (item is null)
            {
                continue;
            }

            present += item.Present;
            absent += item.Absent;
            late += item.Late;
            excused += item.Excused;
        }

        return new AttendanceCounts(present, absent, late, excused);
    }
}

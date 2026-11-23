using Eleven.Domain.Pricing;

namespace Eleven.Domain.Attendance;

public static class AttendanceCalculator
{
    public static AttendanceSummary Summarize(AttendanceCounts counts)
    {
        ArgumentNullException.ThrowIfNull(counts);

        var denominator = counts.Present + counts.Late + counts.Absent;
        if (denominator <= 0)
        {
            return new AttendanceSummary(counts, null);
        }

        var numerator = counts.Present + counts.Late;
        var percentage = MoneyMath.Round2((decimal)numerator * 100m / denominator);
        return new AttendanceSummary(counts, percentage);
    }
}

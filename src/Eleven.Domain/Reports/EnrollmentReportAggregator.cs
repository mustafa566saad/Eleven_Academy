using Eleven.Domain.Enrollments;

namespace Eleven.Domain.Reports;

public static class EnrollmentReportAggregator
{
    public static EnrollmentStatusCounts BuildCounts(IReadOnlyList<(EnrollmentStatus Status, int Count)> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        int active = 0, suspended = 0, completed = 0, cancelled = 0;

        foreach (var (status, count) in rows)
        {
            switch (status)
            {
                case EnrollmentStatus.Active:
                    active += count;
                    break;
                case EnrollmentStatus.Suspended:
                    suspended += count;
                    break;
                case EnrollmentStatus.Completed:
                    completed += count;
                    break;
                case EnrollmentStatus.Cancelled:
                    cancelled += count;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(rows), status, "Unsupported enrollment status.");
            }
        }

        var total = active + suspended + completed + cancelled;
        return new EnrollmentStatusCounts(active, suspended, completed, cancelled, total);
    }
}

namespace Eleven.Domain.Attendance;

public sealed record AttendanceSummary(AttendanceCounts Counts, decimal? Percentage);

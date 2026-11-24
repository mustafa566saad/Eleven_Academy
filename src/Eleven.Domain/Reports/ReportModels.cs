namespace Eleven.Domain.Reports;

public enum RevenueGroupBy
{
    Month = 0,
    Week = 1
}

public sealed record RevenuePointInput(DateOnly LocalDate, decimal Amount);

public sealed record RevenuePeriodSummary(
    string PeriodKey,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    decimal Revenue,
    int PaymentCount);

public sealed record CohortFillRateResult(
    int EnrolledCount,
    int? Capacity,
    decimal? FillRatePercentage);

public sealed record EnrollmentStatusCounts(
    int Active,
    int Suspended,
    int Completed,
    int Cancelled,
    int Total);

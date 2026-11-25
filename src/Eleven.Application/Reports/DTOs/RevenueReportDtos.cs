namespace Eleven.Application.Reports.DTOs;

public sealed record RevenueReportQuery(
    DateOnly? From = null,
    DateOnly? To = null,
    string? GroupBy = "month");

public sealed record RevenueReportResponse(
    decimal TotalRevenue,
    int PaymentCount,
    string Currency,
    DateOnly From,
    DateOnly To,
    string GroupBy,
    IReadOnlyList<RevenuePeriodDto> Periods);

public sealed record RevenuePeriodDto(
    string PeriodKey,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    decimal Revenue,
    int PaymentCount);

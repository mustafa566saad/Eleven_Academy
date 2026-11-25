namespace Eleven.Application.Reports.DTOs;

public sealed record AdminDashboardResponse(
    int ActiveStudentCount,
    int ActiveEnrollmentCount,
    decimal TotalRevenueCollected,
    decimal OutstandingBalance,
    int OverdueInstallmentCount,
    string Currency,
    IReadOnlyList<CohortFillRateDto> CohortFillRates);

public sealed record CohortFillRateDto(
    Guid CohortId,
    string CohortCode,
    string CourseTitle,
    int EnrolledCount,
    int? Capacity,
    decimal? FillRatePercentage);

namespace Eleven.Application.Reports.DTOs;

public sealed record OverdueReportQuery(
    Guid? CohortId = null,
    Guid? StudentId = null,
    int? MinDaysOverdue = null,
    int Page = 1,
    int PageSize = 20);

public sealed record OverdueInstallmentItemDto(
    Guid InstallmentId,
    Guid EnrollmentId,
    int SequenceNumber,
    Guid StudentId,
    string? StudentName,
    string? StudentEmail,
    string? StudentPhone,
    Guid CohortId,
    string CohortCode,
    DateOnly DueDate,
    decimal Amount,
    decimal PaidAmount,
    decimal RemainingAmount,
    int DaysOverdue);

public sealed record OverdueReportResponse(
    decimal TotalOverdueAmount,
    int TotalCount,
    int Page,
    int PageSize,
    IReadOnlyList<OverdueInstallmentItemDto> Items);

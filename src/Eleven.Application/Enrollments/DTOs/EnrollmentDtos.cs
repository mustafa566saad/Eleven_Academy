using Eleven.Domain.Enrollments;
using Eleven.Domain.Pricing;

namespace Eleven.Application.Enrollments.DTOs;

public record CreateEnrollmentRequest(
    Guid StudentId,
    Guid CohortId,
    Guid PlanId,
    IReadOnlyList<string>? CouponCodes = null,
    DateOnly? FirstDueDate = null,
    string? Notes = null);

public record EnrollmentDetailDto(
    Guid Id,
    Guid StudentId,
    Guid CohortId,
    Guid PlanId,
    EnrollmentStatus Status,
    SnapshotPriceData SnapshotPriceData,
    DateTimeOffset EnrolledAt,
    DateTimeOffset? CancelledAt,
    string? Notes,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal Outstanding,
    IReadOnlyList<InstallmentDetailDto> Installments)
{
    public SnapshotPriceData PriceSnapshot => SnapshotPriceData;
}

public record InstallmentDetailDto(
    Guid Id,
    int Sequence,
    DateOnly DueDate,
    decimal Amount,
    decimal PaidAmount,
    InstallmentStatus Status);

public record AdminEnrollmentSummaryDto(
    Guid Id,
    Guid StudentId,
    string? StudentName,
    string? StudentEmail,
    Guid CohortId,
    string? CohortCode,
    Guid PlanId,
    string? PlanName,
    EnrollmentStatus Status,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal Outstanding,
    DateTimeOffset EnrolledAt);

public record EnrollmentInstallmentsDto(
    Guid EnrollmentId,
    EnrollmentBalance Balance,
    IReadOnlyList<InstallmentItemDto> Items);

public record InstallmentItemDto(
    Guid Id,
    int Sequence,
    DateOnly DueDate,
    decimal Amount,
    decimal PaidAmount,
    decimal Remaining,
    InstallmentStatus Status,
    InstallmentStatus EffectiveStatus);



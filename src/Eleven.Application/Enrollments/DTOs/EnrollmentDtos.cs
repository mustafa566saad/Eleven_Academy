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

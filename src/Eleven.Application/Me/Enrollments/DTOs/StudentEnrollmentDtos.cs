using Eleven.Domain.Enrollments;

namespace Eleven.Application.Me.Enrollments.DTOs;

public record StudentEnrollmentDto(
    Guid Id,
    Guid CohortId,
    string? CohortCode,
    Guid CourseId,
    Guid? PlanId,
    string? PlanName,
    EnrollmentStatus Status,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal Outstanding,
    DateTimeOffset EnrolledAt);

public record StudentInstallmentDto(
    Guid Id,
    int Sequence,
    DateOnly DueDate,
    decimal Amount,
    decimal PaidAmount,
    decimal Remaining,
    InstallmentStatus Status,
    InstallmentStatus EffectiveStatus);

public record StudentEnrollmentInstallmentsDto(
    Guid EnrollmentId,
    EnrollmentBalance Balance,
    IReadOnlyList<StudentInstallmentDto> Installments);

public record StudentPaymentAllocationDto(
    Guid InstallmentId,
    decimal Amount);

public record StudentPaymentDto(
    Guid Id,
    Guid EnrollmentId,
    decimal Amount,
    PaymentMethod Method,
    PaymentStatus Status,
    DateTimeOffset ReceivedAt,
    DateTimeOffset? RefundedAt,
    IReadOnlyList<StudentPaymentAllocationDto> Allocations);

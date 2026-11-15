using Eleven.Domain.Enrollments;

namespace Eleven.Application.Payments.Refund;

public record RefundPaymentRequest(string Reason);

public record RefundPaymentAllocationDto(
    Guid Id,
    Guid InstallmentId,
    decimal Amount);

public record RefundedPaymentDto(
    Guid Id,
    Guid EnrollmentId,
    decimal Amount,
    PaymentMethod Method,
    PaymentStatus Status,
    DateTimeOffset ReceivedAt,
    string? ReceivedBy,
    string? Notes,
    string? ClientRequestId,
    DateTimeOffset? RefundedAt,
    string? RefundedBy,
    string? RefundReason,
    DateTimeOffset CreatedAt,
    IReadOnlyList<RefundPaymentAllocationDto> Allocations);

public record RefundPaymentResult(
    RefundedPaymentDto Payment,
    EnrollmentBalance Balance);

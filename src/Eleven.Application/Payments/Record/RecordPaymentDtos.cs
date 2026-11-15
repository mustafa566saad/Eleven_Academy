using System.Text.Json.Serialization;
using Eleven.Domain.Enrollments;

namespace Eleven.Application.Payments.Record;

public record RecordPaymentRequest(
    decimal Amount,
    Guid? TargetInstallmentId = null,
    DateTimeOffset? ReceivedAt = null,
    string? Notes = null,
    string? ClientRequestId = null);

public record PaymentAllocationDto(
    Guid Id,
    Guid InstallmentId,
    decimal Amount);

public record PaymentDto(
    Guid Id,
    Guid EnrollmentId,
    decimal Amount,
    PaymentMethod Method,
    PaymentStatus Status,
    DateTimeOffset ReceivedAt,
    string? ReceivedBy,
    string? Notes,
    string? ClientRequestId,
    DateTimeOffset CreatedAt,
    IReadOnlyList<PaymentAllocationDto> Allocations);

public record RecordCashPaymentResult(
    PaymentDto Payment,
    EnrollmentBalance Balance,
    [property: JsonIgnore] bool IsCreated = true);

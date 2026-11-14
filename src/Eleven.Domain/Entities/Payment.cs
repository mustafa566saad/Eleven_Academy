using Eleven.Domain.Enrollments;

namespace Eleven.Domain.Entities;

public class Payment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EnrollmentId { get; set; }
    public decimal Amount { get; set; }
    public PaymentMethod Method { get; set; }
    public PaymentStatus Status { get; set; } = PaymentStatus.Completed;
    public DateTimeOffset ReceivedAt { get; set; }
    public string? ReceivedBy { get; set; }
    public string? Notes { get; set; }
    public string? ClientRequestId { get; set; }
    public DateTimeOffset? RefundedAt { get; set; }
    public string? RefundedBy { get; set; }
    public string? RefundReason { get; set; }
    public string? GatewayName { get; set; }
    public string? GatewayTransactionId { get; set; }
    public string? GatewayStatus { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public Enrollment Enrollment { get; set; } = null!;
    public ICollection<PaymentAllocation> Allocations { get; set; } = new List<PaymentAllocation>();
}


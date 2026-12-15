namespace Eleven.Domain.Entities;

public class DiscountRedemption
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DiscountId { get; set; }
    public Guid StudentId { get; set; }
    public Guid? RequestId { get; set; }
    public RedemptionStatus Status { get; set; }
    public DateTimeOffset? ReservedUntil { get; set; }
    public DateTimeOffset? ReleasedAt { get; set; }
    public DateTimeOffset? AppliedAt { get; set; }
    public string? Code { get; set; }
    public decimal? Savings { get; set; }
    public Guid? EnrollmentId { get; set; }
    public DateTimeOffset RedeemedAt { get; set; }

    public Discount Discount { get; set; } = null!;
    public Enrollment? Enrollment { get; set; } = null!;
}

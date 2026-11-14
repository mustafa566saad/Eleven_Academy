namespace Eleven.Domain.Entities;

public class DiscountRedemption
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DiscountId { get; set; }
    public Guid StudentId { get; set; }
    public Guid EnrollmentId { get; set; }
    public DateTimeOffset RedeemedAt { get; set; }

    public Discount Discount { get; set; } = null!;
    public Enrollment Enrollment { get; set; } = null!;
}


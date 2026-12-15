using Eleven.Domain.Common;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Pricing;

namespace Eleven.Domain.Entities;

public class Enrollment : IAuditable, ISoftDeletable
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid StudentId { get; set; }
    public Guid CohortId { get; set; }
    public Guid? BillingEnrollmentId { get; set; }
    public Guid? PlanId { get; set; }
    public EnrollmentStatus Status { get; set; } = EnrollmentStatus.Active;
    public SnapshotPriceData SnapshotPriceData { get; set; } = null!;
    public DateTimeOffset EnrolledAt { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public string? Notes { get; set; }
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }

    public Cohort Cohort { get; set; } = null!;
    public PricingPlan? Plan { get; set; } = null!;
    public ICollection<Installment> Installments { get; set; } = new List<Installment>();
    public ICollection<Payment> Payments { get; set; } = new List<Payment>();
    public ICollection<DiscountRedemption> DiscountRedemptions { get; set; } = new List<DiscountRedemption>();
}

namespace Eleven.Domain.Entities;

public enum RedemptionStatus { Redeemed, Reserved, Released, Reversed }

public class DiscountTarget
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DiscountId { get; set; }
    public Guid? CourseId { get; set; }
    public Guid? PlanId { get; set; }
    public Guid? CohortId { get; set; }
    public Guid? PackageId { get; set; }
    public Guid TargetId => (CourseId ?? PlanId ?? CohortId ?? PackageId)!.Value;
}

public class DiscountStudent
{
    public Guid DiscountId { get; set; }
    public Guid StudentId { get; set; }
}

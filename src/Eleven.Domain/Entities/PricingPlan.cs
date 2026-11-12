using Eleven.Domain.Common;
using Eleven.Domain.Pricing;

namespace Eleven.Domain.Entities;

public class PricingPlan : ISoftDeletable, IAuditable
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CourseId { get; set; }
    public Course Course { get; set; } = null!;
    public string Name { get; set; } = string.Empty;
    public PricingPlanType Type { get; set; } = PricingPlanType.Full;
    public decimal Price { get; set; }
    public decimal? DiscountedPrice { get; set; }
    public int InstallmentsCount { get; set; } = 1;
    public decimal? InstallmentAmount { get; set; }
    public int? DueDayOfMonth { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset? StartsAt { get; set; }
    public DateTimeOffset? EndsAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? CreatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }

    // Aliases matching domain doc
    public PricingPlanType PlanType { get => Type; set => Type = value; }
    public decimal? FullAmount { get => Price; set => Price = value ?? 0m; }
    public decimal? DiscountedFullAmount { get => DiscountedPrice; set => DiscountedPrice = value; }
    public int? InstallmentCount { get => InstallmentsCount; set => InstallmentsCount = value ?? 1; }
    public DateTimeOffset? ValidFrom { get => StartsAt; set => StartsAt = value; }
    public DateTimeOffset? ValidTo { get => EndsAt; set => EndsAt = value; }
}


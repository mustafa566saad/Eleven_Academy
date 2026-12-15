using Eleven.Domain.Common;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;

namespace Eleven.Domain.Entities;

public class Discount : ISoftDeletable, IAuditable
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string? NormalizedCode { get; private set; }
    public decimal? MaxDiscountAmount { get; set; }
    public byte[] RowVersion { get; set; } = [];
    public List<DiscountTarget> Targets { get; set; } = [];
    public List<DiscountStudent> Students { get; set; } = [];
    public string? Code { get; set; }
    public string Name { get; set; } = string.Empty;
    public DiscountType Type { get; set; } = DiscountType.Percentage;
    public decimal Value { get; set; }
    public DiscountScope Scope { get; set; } = DiscountScope.All;
    public Guid? ScopeEntityId { get; set; }
    public int? GlobalLimit { get; set; }
    public int UsageCount { get; set; }
    public int? PerUserLimit { get; set; }
    public DateTimeOffset? StartsAt { get; set; }
    public DateTimeOffset? EndsAt { get; set; }
    public bool IsActive { get; set; } = true;
    public StackingPolicy Stacking { get; set; } = StackingPolicy.Stackable;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? CreatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }

    // Aliases matching domain doc
    public int? MaxUsageCount { get => GlobalLimit; set => GlobalLimit = value; }
    public DateTimeOffset? ValidFrom { get => StartsAt; set => StartsAt = value; }
    public DateTimeOffset? ValidTo { get => EndsAt; set => EndsAt = value; }
    public StackingPolicy StackingPolicy { get => Stacking; set => Stacking = value; }
}

using System.Text.Json.Serialization;

namespace Eleven.Domain.Pricing;

public record PlanConfig(PricingPlanType Type, int InstallmentsCount)
{
    public int InstallmentCount => InstallmentsCount;
}

public record DiscountInput(
    Guid Id,
    string? Code,
    DiscountType Type,
    decimal Value,
    StackingPolicy Stacking,
    bool IsActive,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt,
    int? GlobalLimit,
    int? PerUserLimit)
{
    public DateTimeOffset? ValidFrom => StartsAt;
    public DateTimeOffset? ValidTo => EndsAt;
    public int? MaxUsageCount => GlobalLimit;
}

public record DiscountUsage(int GlobalUsed, int UserUsed);

public record PricingInput(
    decimal BasePrice,
    PlanConfig Plan,
    IReadOnlyList<DiscountInput> Discounts,
    IReadOnlyDictionary<Guid, DiscountUsage> Usage,
    IReadOnlyList<string> CouponCodes,
    DateTimeOffset AsOf);

public record AppliedDiscount(
    Guid Id,
    string? Code,
    DiscountType Type,
    decimal Value,
    decimal AmountOff);

public record RejectedDiscount(
    Guid Id,
    DiscountRejectionReason Reason);

public record PriceBreakdown(
    decimal Subtotal,
    IReadOnlyList<AppliedDiscount> Applied,
    IReadOnlyList<RejectedDiscount> Rejected,
    decimal DiscountTotal,
    decimal Total,
    PricingPlanType PlanType,
    IReadOnlyList<decimal> Installments,
    string Currency);

public record SnapshotPriceData(
    [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
    [property: JsonPropertyName("planType")] PricingPlanType PlanType,
    [property: JsonPropertyName("subtotal")] decimal Subtotal,
    [property: JsonPropertyName("appliedDiscounts")] IReadOnlyList<AppliedDiscount> AppliedDiscounts,
    [property: JsonPropertyName("total")] decimal Total,
    [property: JsonPropertyName("installments")] IReadOnlyList<decimal> Installments,
    [property: JsonPropertyName("currency")] string Currency,
    [property: JsonPropertyName("calculatedAt")] DateTimeOffset CalculatedAt)
{
    public const int CurrentSchemaVersion = 1;

    [JsonIgnore]
    public IReadOnlyList<AppliedDiscount> Applied => AppliedDiscounts;

    [JsonConstructor]
    public SnapshotPriceData(
        PricingPlanType planType,
        decimal subtotal,
        IReadOnlyList<AppliedDiscount> appliedDiscounts,
        decimal total,
        IReadOnlyList<decimal> installments,
        string currency,
        DateTimeOffset calculatedAt,
        int schemaVersion = CurrentSchemaVersion)
        : this(schemaVersion, planType, subtotal, appliedDiscounts, total, installments, currency, calculatedAt)
    {
    }
}

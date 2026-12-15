namespace Eleven.Application.Pricing.Preview.DTOs;

public record DiscountUsageOverride(
    int GlobalUsed = 0,
    int UserUsed = 0);

public record CalculatePriceRequest(
    Guid PlanId,
    IReadOnlyList<string>? CouponCodes = null,
    Guid? UserId = null,
    DateTimeOffset? AsOf = null,
    IReadOnlyDictionary<Guid, DiscountUsageOverride>? UsageOverrides = null,
    Guid? StudentId = null,
    Guid? CohortId = null,
    Guid? PackageId = null,
    Guid[]? AdditionalCohortIds = null);

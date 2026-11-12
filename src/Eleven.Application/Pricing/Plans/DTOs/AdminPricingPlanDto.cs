using Eleven.Domain.Pricing;

namespace Eleven.Application.Pricing.Plans.DTOs;

public record AdminPricingPlanDto(
    Guid Id,
    Guid CourseId,
    string Name,
    PricingPlanType Type,
    decimal Price,
    decimal? DiscountedPrice,
    int InstallmentsCount,
    decimal? InstallmentAmount,
    int? DueDayOfMonth,
    bool IsActive,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

public record CreatePricingPlanRequest(
    Guid CourseId,
    string Name,
    PricingPlanType Type,
    decimal Price,
    decimal? DiscountedPrice,
    int? InstallmentsCount,
    decimal? InstallmentAmount,
    int? DueDayOfMonth,
    bool IsActive,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt);

public record UpdatePricingPlanRequest(
    Guid CourseId,
    string Name,
    PricingPlanType Type,
    decimal Price,
    decimal? DiscountedPrice,
    int? InstallmentsCount,
    decimal? InstallmentAmount,
    int? DueDayOfMonth,
    bool IsActive,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt);

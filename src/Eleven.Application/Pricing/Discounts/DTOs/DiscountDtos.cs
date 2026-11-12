using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;

namespace Eleven.Application.Pricing.Discounts.DTOs;

public record AdminDiscountDto(
    Guid Id,
    string? Code,
    string Name,
    DiscountType Type,
    decimal Value,
    DiscountScope Scope,
    Guid? ScopeEntityId,
    int? GlobalLimit,
    int UsageCount,
    int? PerUserLimit,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt,
    bool IsActive,
    StackingPolicy Stacking,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

public record CreateDiscountRequest(
    string? Code,
    string Name,
    DiscountType Type,
    decimal Value,
    DiscountScope Scope = DiscountScope.All,
    Guid? ScopeEntityId = null,
    int? GlobalLimit = null,
    int? PerUserLimit = null,
    DateTimeOffset? StartsAt = null,
    DateTimeOffset? EndsAt = null,
    bool IsActive = true,
    StackingPolicy Stacking = StackingPolicy.Stackable);

public record UpdateDiscountRequest(
    string? Code,
    string Name,
    DiscountType Type,
    decimal Value,
    DiscountScope Scope = DiscountScope.All,
    Guid? ScopeEntityId = null,
    int? GlobalLimit = null,
    int? PerUserLimit = null,
    DateTimeOffset? StartsAt = null,
    DateTimeOffset? EndsAt = null,
    bool IsActive = true,
    StackingPolicy Stacking = StackingPolicy.Stackable);

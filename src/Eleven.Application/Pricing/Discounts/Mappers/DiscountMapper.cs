using Eleven.Application.Pricing.Discounts.DTOs;
using Eleven.Domain.Entities;

namespace Eleven.Application.Pricing.Discounts.Mappers;

public static class DiscountMapper
{
    public static AdminDiscountDto ToAdminDto(Discount discount)
    {
        return new AdminDiscountDto(
            Id: discount.Id,
            Code: discount.Code,
            Name: discount.Name,
            Type: discount.Type,
            Value: discount.Value,
            Scope: discount.Scope,
            ScopeEntityId: discount.ScopeEntityId,
            GlobalLimit: discount.GlobalLimit,
            UsageCount: discount.UsageCount,
            PerUserLimit: discount.PerUserLimit,
            StartsAt: discount.StartsAt,
            EndsAt: discount.EndsAt,
            IsActive: discount.IsActive,
            Stacking: discount.Stacking,
            CreatedAt: discount.CreatedAt,
            UpdatedAt: discount.UpdatedAt);
    }
}

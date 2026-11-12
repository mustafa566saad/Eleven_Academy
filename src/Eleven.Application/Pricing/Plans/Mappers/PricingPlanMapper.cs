using Eleven.Application.Pricing.Plans.DTOs;
using Eleven.Domain.Entities;

namespace Eleven.Application.Pricing.Plans.Mappers;

public static class PricingPlanMapper
{
    public static AdminPricingPlanDto ToAdminDto(PricingPlan plan)
    {
        return new AdminPricingPlanDto(
            Id: plan.Id,
            CourseId: plan.CourseId,
            Name: plan.Name,
            Type: plan.Type,
            Price: plan.Price,
            DiscountedPrice: plan.DiscountedPrice,
            InstallmentsCount: plan.InstallmentsCount,
            InstallmentAmount: plan.InstallmentAmount,
            DueDayOfMonth: plan.DueDayOfMonth,
            IsActive: plan.IsActive,
            StartsAt: plan.StartsAt,
            EndsAt: plan.EndsAt,
            CreatedAt: plan.CreatedAt,
            UpdatedAt: plan.UpdatedAt);
    }
}

using Eleven.Application.Pricing.Discounts.DTOs;
using Eleven.Domain.Entities;

namespace Eleven.Application.Pricing.Discounts.Mappers;

[Riok.Mapperly.Abstractions.Mapper]
public static partial class DiscountMapper
{
    public static partial CreateDiscountRequest ToCreate(UpdateDiscountRequest request);

    public static AdminDiscountDto ToAdminDto(Discount discount, int redeemed, int held, bool available)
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
            UsageCount: redeemed,
            PerUserLimit: discount.PerUserLimit,
            StartsAt: discount.StartsAt,
            EndsAt: discount.EndsAt,
            IsActive: discount.IsActive,
            Stacking: discount.Stacking,
            CreatedAt: discount.CreatedAt,
            UpdatedAt: discount.UpdatedAt, PerStudentLimit: discount.PerUserLimit,
            MaxDiscountAmount: discount.MaxDiscountAmount, EligibleStudentIds: discount.Students.Count == 0
                ? null : discount.Students.Select(x => x.StudentId).ToArray(),
            CourseIds: Targets(2), PlanIds: Targets(3), PackageIds: Targets(4), CohortIds: Targets(5),
            Version: Convert.ToBase64String(discount.RowVersion), IsAvailable: available, Reserved: held);

        Guid[]? Targets(int scope) => (int)discount.Scope != scope ? null :
            discount.Targets.Count > 0 ? discount.Targets.Select(x => x.TargetId).ToArray() :
            discount.ScopeEntityId.HasValue ? [discount.ScopeEntityId.Value] : null;
    }
}

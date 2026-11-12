using Eleven.Application.Pricing.Plans.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Pricing;

namespace Eleven.Application.Common.Interfaces;

public interface IPricingPlanService
{
    Task<Result<PagedResult<AdminPricingPlanDto>>> GetAdminPlansAsync(
        Guid? courseId,
        PricingPlanType? type,
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result<AdminPricingPlanDto>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Result<AdminPricingPlanDto>> CreateAsync(
        Guid courseId,
        string name,
        PricingPlanType type,
        decimal price,
        decimal? discountedPrice,
        int installmentsCount,
        decimal? installmentAmount,
        int? dueDayOfMonth,
        bool isActive,
        DateTimeOffset? startsAt,
        DateTimeOffset? endsAt,
        CancellationToken cancellationToken = default);

    Task<Result<AdminPricingPlanDto>> UpdateAsync(
        Guid id,
        Guid courseId,
        string name,
        PricingPlanType type,
        decimal price,
        decimal? discountedPrice,
        int installmentsCount,
        decimal? installmentAmount,
        int? dueDayOfMonth,
        bool isActive,
        DateTimeOffset? startsAt,
        DateTimeOffset? endsAt,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default);
}

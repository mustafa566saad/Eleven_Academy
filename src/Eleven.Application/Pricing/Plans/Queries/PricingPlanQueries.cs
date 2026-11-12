using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Pricing.Plans.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Pricing;

namespace Eleven.Application.Pricing.Plans.Queries;

public record GetAdminPricingPlansQuery(
    Guid? CourseId = null,
    PricingPlanType? Type = null,
    bool? IsActive = null,
    int Page = 1,
    int PageSize = 10) : IQuery<PagedResult<AdminPricingPlanDto>>;

public class GetAdminPricingPlansQueryHandler(IPricingPlanService pricingPlanService)
    : IQueryHandler<GetAdminPricingPlansQuery, PagedResult<AdminPricingPlanDto>>
{
    public Task<Result<PagedResult<AdminPricingPlanDto>>> HandleAsync(GetAdminPricingPlansQuery query, CancellationToken cancellationToken = default)
    {
        return pricingPlanService.GetAdminPlansAsync(
            query.CourseId,
            query.Type,
            query.IsActive,
            query.Page,
            query.PageSize,
            cancellationToken);
    }
}

public record GetAdminPricingPlanByIdQuery(Guid Id) : IQuery<AdminPricingPlanDto>;

public class GetAdminPricingPlanByIdQueryHandler(IPricingPlanService pricingPlanService)
    : IQueryHandler<GetAdminPricingPlanByIdQuery, AdminPricingPlanDto>
{
    public Task<Result<AdminPricingPlanDto>> HandleAsync(GetAdminPricingPlanByIdQuery query, CancellationToken cancellationToken = default)
    {
        return pricingPlanService.GetByIdAsync(query.Id, cancellationToken);
    }
}

using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Pricing.Discounts.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Pricing;

namespace Eleven.Application.Pricing.Discounts.Queries;

public record GetAdminDiscountsQuery(
    bool? IsActive = null,
    DiscountType? Type = null,
    string? SearchCode = null,
    int Page = 1,
    int PageSize = 10) : IQuery<PagedResult<AdminDiscountDto>>;

public class GetAdminDiscountsQueryHandler(IDiscountService discountService)
    : IQueryHandler<GetAdminDiscountsQuery, PagedResult<AdminDiscountDto>>
{
    public Task<Result<PagedResult<AdminDiscountDto>>> HandleAsync(
        GetAdminDiscountsQuery query,
        CancellationToken cancellationToken = default)
    {
        return discountService.GetAdminDiscountsAsync(
            query.IsActive,
            query.Type,
            query.SearchCode,
            query.Page,
            query.PageSize,
            cancellationToken);
    }
}

public record GetAdminDiscountByIdQuery(Guid Id) : IQuery<AdminDiscountDto>;

public class GetAdminDiscountByIdQueryHandler(IDiscountService discountService)
    : IQueryHandler<GetAdminDiscountByIdQuery, AdminDiscountDto>
{
    public Task<Result<AdminDiscountDto>> HandleAsync(
        GetAdminDiscountByIdQuery query,
        CancellationToken cancellationToken = default)
    {
        return discountService.GetByIdAsync(query.Id, cancellationToken);
    }
}

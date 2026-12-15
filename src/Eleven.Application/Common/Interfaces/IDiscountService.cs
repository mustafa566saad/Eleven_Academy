using Eleven.Application.Pricing.Discounts.Queries;
using Eleven.Domain.Entities;
using Eleven.Application.Pricing.Discounts.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;

namespace Eleven.Application.Common.Interfaces;

public interface IDiscountService
{
    Task<Result<PagedResult<AdminDiscountDto>>> GetAdminDiscountsAsync(
        GetAdminDiscountsQuery query, CancellationToken ct);
    Task<Result<AdminDiscountDto>> GetByIdAsync(Guid id, CancellationToken ct);
    Task<Result<AdminDiscountDto>> SaveAsync(Guid? id, CreateDiscountRequest? input, DiscountPatch? patch, CancellationToken ct);
    Task<Result<PromotionStatistics>> StatsAsync(Guid id, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct);
    Task<Result<PagedResult<RedemptionDto>>> HistoryAsync(Guid id, RedemptionStatus? status, DateTimeOffset? from,
        DateTimeOffset? to, int page, int pageSize, CancellationToken ct);
    Task<Result> DeleteAsync(Guid id, CancellationToken ct);
}

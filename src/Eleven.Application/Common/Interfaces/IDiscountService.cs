using Eleven.Application.Pricing.Discounts.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;

namespace Eleven.Application.Common.Interfaces;

public interface IDiscountService
{
    Task<Result<PagedResult<AdminDiscountDto>>> GetAdminDiscountsAsync(
        bool? isActive,
        DiscountType? type,
        string? searchCode,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result<AdminDiscountDto>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Result<AdminDiscountDto>> CreateAsync(
        string? code,
        string name,
        DiscountType type,
        decimal value,
        DiscountScope scope,
        Guid? scopeEntityId,
        int? globalLimit,
        int? perUserLimit,
        DateTimeOffset? startsAt,
        DateTimeOffset? endsAt,
        bool isActive,
        StackingPolicy stacking,
        CancellationToken cancellationToken = default);

    Task<Result<AdminDiscountDto>> UpdateAsync(
        Guid id,
        string? code,
        string name,
        DiscountType type,
        decimal value,
        DiscountScope scope,
        Guid? scopeEntityId,
        int? globalLimit,
        int? perUserLimit,
        DateTimeOffset? startsAt,
        DateTimeOffset? endsAt,
        bool isActive,
        StackingPolicy stacking,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default);
}

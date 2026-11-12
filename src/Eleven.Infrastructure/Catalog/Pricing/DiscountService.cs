using Eleven.Application.Common.Interfaces;
using Eleven.Application.Pricing.Discounts.DTOs;
using Eleven.Application.Pricing.Discounts.Mappers;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Eleven.Infrastructure.Catalog.Pricing;

public class DiscountService(
    ElevenDbContext dbContext,
    IDateTimeProvider dateTimeProvider,
    ILogger<DiscountService> logger) : IDiscountService
{
    public async Task<Result<PagedResult<AdminDiscountDto>>> GetAdminDiscountsAsync(
        bool? isActive,
        DiscountType? type,
        string? searchCode,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = dbContext.Discounts.AsNoTracking();

        if (isActive.HasValue)
        {
            query = query.Where(d => d.IsActive == isActive.Value);
        }

        if (type.HasValue)
        {
            query = query.Where(d => d.Type == type.Value);
        }

        if (!string.IsNullOrWhiteSpace(searchCode))
        {
            var normalizedSearch = searchCode.Trim().ToUpperInvariant();
            query = query.Where(d => d.Code != null && d.Code.Contains(normalizedSearch));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(d => d.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var dtos = items.Select(DiscountMapper.ToAdminDto).ToList();
        return Result.Success(new PagedResult<AdminDiscountDto>(dtos, totalCount, page, pageSize));
    }

    public async Task<Result<AdminDiscountDto>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var discount = await dbContext.Discounts
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

        if (discount is null)
        {
            return Result.Failure<AdminDiscountDto>(
                Error.NotFound("Discount.NotFound", $"Discount with ID '{id}' was not found."));
        }

        return Result.Success(DiscountMapper.ToAdminDto(discount));
    }

    public async Task<Result<AdminDiscountDto>> CreateAsync(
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
        CancellationToken cancellationToken = default)
    {
        var normalizedCode = string.IsNullOrWhiteSpace(code) ? null : code.Trim().ToUpperInvariant();

        if (normalizedCode != null)
        {
            var codeExists = await dbContext.Discounts
                .AnyAsync(d => d.Code == normalizedCode, cancellationToken);

            if (codeExists)
            {
                return Result.Failure<AdminDiscountDto>(
                    Error.Conflict("Discount.CodeConflict", $"A discount with code '{normalizedCode}' already exists."));
            }
        }

        var discount = new Discount
        {
            Id = Guid.NewGuid(),
            Code = normalizedCode,
            Name = name.Trim(),
            Type = type,
            Value = value,
            Scope = scope,
            ScopeEntityId = scopeEntityId,
            GlobalLimit = globalLimit,
            UsageCount = 0,
            PerUserLimit = perUserLimit,
            StartsAt = startsAt,
            EndsAt = endsAt,
            IsActive = isActive,
            Stacking = stacking,
            CreatedAt = dateTimeProvider.UtcNow
        };

        dbContext.Discounts.Add(discount);
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Created discount {Id} with code '{Code}'", discount.Id, discount.Code);
        return Result.Success(DiscountMapper.ToAdminDto(discount));
    }

    public async Task<Result<AdminDiscountDto>> UpdateAsync(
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
        CancellationToken cancellationToken = default)
    {
        var discount = await dbContext.Discounts
            .FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

        if (discount is null)
        {
            return Result.Failure<AdminDiscountDto>(
                Error.NotFound("Discount.NotFound", $"Discount with ID '{id}' was not found."));
        }

        var normalizedCode = string.IsNullOrWhiteSpace(code) ? null : code.Trim().ToUpperInvariant();

        if (normalizedCode != null)
        {
            var codeExists = await dbContext.Discounts
                .AnyAsync(d => d.Code == normalizedCode && d.Id != id, cancellationToken);

            if (codeExists)
            {
                return Result.Failure<AdminDiscountDto>(
                    Error.Conflict("Discount.CodeConflict", $"A discount with code '{normalizedCode}' already exists."));
            }
        }

        discount.Code = normalizedCode;
        discount.Name = name.Trim();
        discount.Type = type;
        discount.Value = value;
        discount.Scope = scope;
        discount.ScopeEntityId = scopeEntityId;
        discount.GlobalLimit = globalLimit;
        discount.PerUserLimit = perUserLimit;
        discount.StartsAt = startsAt;
        discount.EndsAt = endsAt;
        discount.IsActive = isActive;
        discount.Stacking = stacking;
        discount.UpdatedAt = dateTimeProvider.UtcNow;

        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Updated discount {Id}", discount.Id);

        return Result.Success(DiscountMapper.ToAdminDto(discount));
    }

    public async Task<Result> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var discount = await dbContext.Discounts
            .FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

        if (discount is null)
        {
            return Result.Failure(
                Error.NotFound("Discount.NotFound", $"Discount with ID '{id}' was not found."));
        }

        dbContext.Discounts.Remove(discount);
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Soft-deleted discount {Id}", id);
        return Result.Success();
    }
}

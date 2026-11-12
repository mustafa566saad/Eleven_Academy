using Eleven.Application.Common.Interfaces;
using Eleven.Application.Pricing.Plans.DTOs;
using Eleven.Application.Pricing.Plans.Mappers;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Eleven.Infrastructure.Catalog.Pricing;

public class PricingPlanService(
    ElevenDbContext dbContext,
    ILogger<PricingPlanService> logger) : IPricingPlanService
{
    public async Task<Result<PagedResult<AdminPricingPlanDto>>> GetAdminPlansAsync(
        Guid? courseId,
        PricingPlanType? type,
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = dbContext.PricingPlans
            .AsNoTracking();

        if (courseId.HasValue)
        {
            query = query.Where(p => p.CourseId == courseId.Value);
        }

        if (type.HasValue)
        {
            query = query.Where(p => p.Type == type.Value);
        }

        if (isActive.HasValue)
        {
            query = query.Where(p => p.IsActive == isActive.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(p => p.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var dtos = items.Select(PricingPlanMapper.ToAdminDto).ToList();
        return Result.Success(new PagedResult<AdminPricingPlanDto>(dtos, totalCount, page, pageSize));
    }

    public async Task<Result<AdminPricingPlanDto>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var plan = await dbContext.PricingPlans
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

        if (plan is null)
        {
            return Result.Failure<AdminPricingPlanDto>(
                Error.NotFound("PricingPlan.NotFound", $"Pricing plan with ID '{id}' was not found."));
        }

        return Result.Success(PricingPlanMapper.ToAdminDto(plan));
    }

    public async Task<Result<AdminPricingPlanDto>> CreateAsync(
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
        CancellationToken cancellationToken = default)
    {
        var courseExists = await dbContext.Courses
            .AnyAsync(c => c.Id == courseId, cancellationToken);

        if (!courseExists)
        {
            return Result.Failure<AdminPricingPlanDto>(
                Error.NotFound("Course.NotFound", $"Course with ID '{courseId}' was not found."));
        }

        var plan = new PricingPlan
        {
            CourseId = courseId,
            Name = name.Trim(),
            Type = type,
            Price = MoneyMath.Round2(price),
            DiscountedPrice = discountedPrice.HasValue ? MoneyMath.Round2(discountedPrice.Value) : null,
            InstallmentsCount = installmentsCount,
            InstallmentAmount = installmentAmount.HasValue ? MoneyMath.Round2(installmentAmount.Value) : null,
            DueDayOfMonth = dueDayOfMonth,
            IsActive = isActive,
            StartsAt = startsAt,
            EndsAt = endsAt
        };

        dbContext.PricingPlans.Add(plan);
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Created pricing plan {PlanId} for course {CourseId}", plan.Id, courseId);
        return Result.Success(PricingPlanMapper.ToAdminDto(plan));
    }

    public async Task<Result<AdminPricingPlanDto>> UpdateAsync(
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
        CancellationToken cancellationToken = default)
    {
        var courseExists = await dbContext.Courses
            .AnyAsync(c => c.Id == courseId, cancellationToken);

        if (!courseExists)
        {
            return Result.Failure<AdminPricingPlanDto>(
                Error.NotFound("Course.NotFound", $"Course with ID '{courseId}' was not found."));
        }

        var plan = await dbContext.PricingPlans
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

        if (plan is null)
        {
            return Result.Failure<AdminPricingPlanDto>(
                Error.NotFound("PricingPlan.NotFound", $"Pricing plan with ID '{id}' was not found."));
        }

        plan.CourseId = courseId;
        plan.Name = name.Trim();
        plan.Type = type;
        plan.Price = MoneyMath.Round2(price);
        plan.DiscountedPrice = discountedPrice.HasValue ? MoneyMath.Round2(discountedPrice.Value) : null;
        plan.InstallmentsCount = installmentsCount;
        plan.InstallmentAmount = installmentAmount.HasValue ? MoneyMath.Round2(installmentAmount.Value) : null;
        plan.DueDayOfMonth = dueDayOfMonth;
        plan.IsActive = isActive;
        plan.StartsAt = startsAt;
        plan.EndsAt = endsAt;

        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Updated pricing plan {PlanId}", plan.Id);
        return Result.Success(PricingPlanMapper.ToAdminDto(plan));
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var plan = await dbContext.PricingPlans
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

        if (plan is null)
        {
            return Result.Failure(
                Error.NotFound("PricingPlan.NotFound", $"Pricing plan with ID '{id}' was not found."));
        }

        dbContext.PricingPlans.Remove(plan);
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Soft-deleted pricing plan {PlanId}", plan.Id);
        return Result.Success();
    }
}

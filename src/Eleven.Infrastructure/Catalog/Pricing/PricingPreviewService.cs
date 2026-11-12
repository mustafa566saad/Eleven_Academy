using Eleven.Application.Common.Interfaces;
using Eleven.Application.Pricing.Preview.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Eleven.Infrastructure.Catalog.Pricing;

public class PricingPreviewService(
    ElevenDbContext dbContext,
    IDateTimeProvider dateTimeProvider,
    ILogger<PricingPreviewService> logger) : IPricingPreviewService
{
    public async Task<Result<PriceBreakdown>> CalculateAsync(
        CalculatePriceRequest request,
        CancellationToken cancellationToken = default)
    {
        var plan = await dbContext.PricingPlans
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == request.PlanId, cancellationToken);

        if (plan is null)
        {
            return Result.Failure<PriceBreakdown>(
                Error.NotFound("PricingPlan.NotFound", $"Pricing plan with ID '{request.PlanId}' was not found."));
        }

        var couponCodes = request.CouponCodes ?? [];
        var normalizedCodes = couponCodes
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c.Trim().ToUpperInvariant())
            .ToList();

        var candidateDiscounts = await dbContext.Discounts
            .AsNoTracking()
            .Where(d =>
                (d.Scope == DiscountScope.All ||
                 (d.Scope == DiscountScope.Course && d.ScopeEntityId == plan.CourseId) ||
                 (d.Scope == DiscountScope.Plan && d.ScopeEntityId == plan.Id))
                &&
                (
                    (d.Code == null && d.IsActive) ||
                    (d.Code != null && normalizedCodes.Contains(d.Code.ToUpper()))
                ))
            .ToListAsync(cancellationToken);

        var discountInputs = new List<DiscountInput>();
        var usageMap = new Dictionary<Guid, DiscountUsage>();

        foreach (var d in candidateDiscounts)
        {
            discountInputs.Add(new DiscountInput(
                Id: d.Id,
                Code: d.Code,
                Type: d.Type,
                Value: d.Value,
                Stacking: d.Stacking,
                IsActive: d.IsActive,
                StartsAt: d.StartsAt,
                EndsAt: d.EndsAt,
                GlobalLimit: d.GlobalLimit,
                PerUserLimit: d.PerUserLimit));

            if (request.UsageOverrides != null && request.UsageOverrides.TryGetValue(d.Id, out var o))
            {
                usageMap[d.Id] = new DiscountUsage(o.GlobalUsed, o.UserUsed);
            }
            else
            {
                usageMap[d.Id] = new DiscountUsage(d.UsageCount, 0);
            }
        }

        var effectiveAsOf = request.AsOf ?? dateTimeProvider.UtcNow;
        var planConfig = new PlanConfig(plan.Type, plan.InstallmentsCount);

        var pricingInput = new PricingInput(
            BasePrice: plan.Price,
            Plan: planConfig,
            Discounts: discountInputs,
            Usage: usageMap,
            CouponCodes: couponCodes,
            AsOf: effectiveAsOf);

        var breakdown = PricingCalculationService.Calculate(pricingInput);

        logger.LogInformation(
            "Calculated price preview for plan {PlanId}: Subtotal {Subtotal}, Total {Total}, Applied {AppliedCount}",
            plan.Id, breakdown.Subtotal, breakdown.Total, breakdown.Applied.Count);

        return Result.Success(breakdown);
    }
}

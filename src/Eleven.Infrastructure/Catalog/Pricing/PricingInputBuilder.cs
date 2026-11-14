using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Pricing;

public class PricingInputBuilder(ElevenDbContext dbContext) : IPricingInputBuilder
{
    public async Task<PricingInput> BuildAsync(
        PricingPlan plan,
        Guid studentId,
        IReadOnlyList<string>? couponCodes,
        DateTimeOffset asOf,
        CancellationToken cancellationToken = default)
    {
        var rawCodes = couponCodes ?? [];
        var normalizedCodes = rawCodes
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c.Trim().ToUpperInvariant())
            .Distinct()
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

        var candidateIds = candidateDiscounts.Select(d => d.Id).ToList();

        var redemptions = await dbContext.DiscountRedemptions
            .AsNoTracking()
            .Where(r => candidateIds.Contains(r.DiscountId))
            .Select(r => new { r.DiscountId, r.StudentId })
            .ToListAsync(cancellationToken);

        var discountInputs = new List<DiscountInput>(candidateDiscounts.Count);
        var usageMap = new Dictionary<Guid, DiscountUsage>(candidateDiscounts.Count);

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

            var globalUsed = redemptions.Count(r => r.DiscountId == d.Id);
            var userUsed = redemptions.Count(r => r.DiscountId == d.Id && r.StudentId == studentId);
            usageMap[d.Id] = new DiscountUsage(globalUsed, userUsed);
        }

        var planConfig = new PlanConfig(plan.Type, plan.InstallmentsCount);

        return new PricingInput(
            BasePrice: plan.Price,
            Plan: planConfig,
            Discounts: discountInputs,
            Usage: usageMap,
            CouponCodes: rawCodes,
            AsOf: asOf);
    }
}


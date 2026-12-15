using Eleven.Domain.Entities;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Pricing;

internal record PromotionUsage(Discount Discount, int LegacyRows, int NewRows, int Held, int StudentUses)
{
    // UsageCount is the historical aggregate. Older ledger rows overlap it.
    public int Redeemed => Math.Max(LegacyRows, Discount.UsageCount) + NewRows;
    public int Committed => Redeemed + Held;
}

internal static class PromotionQueries
{
    internal static IQueryable<DiscountRedemption> Committed(this ElevenDbContext db, DateTimeOffset now) =>
        db.DiscountRedemptions.Where(r => r.Status == RedemptionStatus.Redeemed ||
            (r.Status == RedemptionStatus.Reserved && r.ReservedUntil > now));

    internal static IQueryable<PromotionUsage> WithUsage(this IQueryable<Discount> query, ElevenDbContext db,
        DateTimeOffset now, Guid student = default) =>
        query.Include(d => d.Students).Include(d => d.Targets).AsSplitQuery().Select(d => new PromotionUsage(d,
            db.DiscountRedemptions.Count(r => r.DiscountId == d.Id && r.Status == RedemptionStatus.Redeemed && r.AppliedAt == null),
            db.DiscountRedemptions.Count(r => r.DiscountId == d.Id && r.Status == RedemptionStatus.Redeemed && r.AppliedAt != null),
            db.DiscountRedemptions.Count(r => r.DiscountId == d.Id && r.Status == RedemptionStatus.Reserved && r.ReservedUntil > now),
            db.DiscountRedemptions.Count(r => r.DiscountId == d.Id && r.StudentId == student &&
                (r.Status == RedemptionStatus.Redeemed || (r.Status == RedemptionStatus.Reserved && r.ReservedUntil > now)))));
}

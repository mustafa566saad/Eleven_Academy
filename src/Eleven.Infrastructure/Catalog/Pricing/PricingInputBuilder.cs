using Eleven.Application.Common.Interfaces;
using Eleven.Application.Pricing.Preview.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Pricing;

public class PricingInputBuilder(ElevenDbContext db) : IPricingInputBuilder
{
    public async Task<Result<PriceBreakdown>> CalculateAsync(PricingPlan plan, Guid studentId,
        IReadOnlyList<string>? couponCodes, DateTimeOffset asOf, CancellationToken ct, Guid? cohortId = null,
        Guid? packageId = null, Guid[]? additionalCohortIds = null, CalculatePriceRequest? simulation = null)
    {
        if (!plan.IsActive || plan.StartsAt > asOf || plan.EndsAt <= asOf)
            return Error.Validation("PricingPlan.Inactive", "");
        var codes = (couponCodes ?? []).Select(x => x?.Trim().ToUpperInvariant() ?? "").ToArray();
        if (codes.Any(x => x.Length is 0 or > 50)) return Error.Validation("Coupon.Invalid", "");
        if (codes.Distinct().Count() != codes.Length) return Error.Validation("Coupon.Duplicate", "");

        var lines = new Dictionary<Guid, Guid> { [cohortId ?? Guid.Empty] = plan.CourseId };
        decimal price = plan.DiscountedPrice ?? plan.Price;
        if (cohortId != null)
        {
            if (!await db.Cohorts.AnyAsync(c => c.Id == cohortId && c.CourseId == plan.CourseId &&
                c.Status == CohortStatus.Open && !c.IsTrial, ct)) return Error.Validation("PricingPlan.Mismatch", "");
        }
        if (packageId != null)
        {
            if (cohortId == null) return Error.Validation("Package.CohortsRequired", "");
            var package = await db.Packages.AsNoTracking().Include(x => x.Courses)
                .SingleOrDefaultAsync(x => x.Id == packageId && x.IsActive, ct);
            var others = additionalCohortIds ?? [];
            var cohorts = await db.Cohorts.AsNoTracking().Where(c => others.Contains(c.Id) && !c.IsTrial &&
                c.Status == CohortStatus.Open && c.Course!.IsPublished).OrderBy(c => c.Id).ToListAsync(ct);
            if (package == null || cohorts.Count != others.Length || others.Contains(cohortId.Value))
                return Error.Validation("Package.Mismatch", "");
            foreach (var c in cohorts) lines.Add(c.Id, c.CourseId);
            if (lines.Count != package.Courses.Count || !lines.Values.ToHashSet().SetEquals(package.Courses.Select(x => x.CourseId)))
                return Error.Validation("Package.Mismatch", "");
            price = package.Price;
        }
        else if (additionalCohortIds is { Length: > 0 }) return Error.Validation("Package.Mismatch", "");

        var candidates = await db.Discounts.AsNoTracking()
            .Where(x => x.Code == null && x.IsActive || codes.Contains(x.NormalizedCode!))
            .WithUsage(db, asOf, studentId).ToListAsync(ct);
        if (codes.Any(code => !candidates.Any(x => x.Discount.NormalizedCode == code)))
            return Error.Validation("Coupon.Invalid", "");

        var discounts = new List<DiscountInput>();
        var usage = new Dictionary<Guid, DiscountUsage>();
        foreach (var row in candidates)
        {
            var d = row.Discount;
            if (d.Students.Count > 0 && !d.Students.Any(x => x.StudentId == studentId))
            {
                if (d.Code == null) continue;
                return Error.Validation(studentId == Guid.Empty ? "Coupon.StudentRequired" : "Coupon.Ineligible", "");
            }
            bool Matches(Guid? id) => id.HasValue && (d.ScopeEntityId == id || d.Targets.Any(t => t.TargetId == id));
            var eligible = lines.Where(line => d.Scope switch
            {
                DiscountScope.All => true,
                DiscountScope.Course => Matches(line.Value),
                DiscountScope.Plan => Matches(plan.Id),
                DiscountScope.Package => Matches(packageId),
                DiscountScope.Cohort => Matches(line.Key),
                _ => false
            }).Select(line => line.Key).ToArray();
            if (eligible.Length == 0)
            {
                if (d.Code == null) continue;
                return Error.Validation("Coupon.ScopeMismatch", "");
            }

            discounts.Add(new(d.Id, d.NormalizedCode, d.Type, d.Value, d.Stacking, d.IsActive, d.StartsAt, d.EndsAt,
                d.GlobalLimit, d.PerUserLimit, d.MaxDiscountAmount, eligible));
            usage[d.Id] = simulation?.UsageOverrides?.TryGetValue(d.Id, out var o) == true
                ? new(o.GlobalUsed, o.UserUsed) : new(row.Committed, row.StudentUses);
        }
        var breakdown = PricingCalculationService.Calculate(new(price, new(plan.Type, plan.InstallmentsCount),
            discounts, usage, codes, asOf, lines.Keys.ToArray()));
        // Legacy admin simulations explicitly report rejected discounts alongside the calculated price.
        if (simulation == null)
        {
            foreach (var rejection in breakdown.Rejected)
                if (discounts.Any(d => d.Id == rejection.Id && d.Code != null))
                    return Error.Validation($"Coupon.{rejection.Reason}", "");
            breakdown = breakdown with { Rejected = [] };
        }
        return breakdown;
    }
}

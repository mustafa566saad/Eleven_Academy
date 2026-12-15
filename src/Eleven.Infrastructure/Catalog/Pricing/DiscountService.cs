using Eleven.Application.Common.Interfaces;
using Eleven.Application.Pricing.Discounts.DTOs;
using Eleven.Application.Pricing.Discounts.Mappers;
using Eleven.Application.Pricing.Discounts.Queries;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Infrastructure.Catalog.Admissions;
using Eleven.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Pricing;

public class DiscountService(ElevenDbContext db, IDateTimeProvider clock,
    IValidator<CreateDiscountRequest> validator) : IDiscountService
{
    private static Error Missing => Error.NotFound("Discount.NotFound", "");

    private AdminDiscountDto Map(PromotionUsage row)
    {
        var now = clock.UtcNowOffset;
        var d = row.Discount;
        return DiscountMapper.ToAdminDto(d, row.Redeemed, row.Held, d.IsActive && !(d.StartsAt > now)
            && !(d.EndsAt <= now) && !(row.Committed >= d.GlobalLimit));
    }

    public async Task<Result<PagedResult<AdminDiscountDto>>> GetAdminDiscountsAsync(GetAdminDiscountsQuery q, CancellationToken ct)
    {
        var now = clock.UtcNowOffset;
        var query = db.Discounts.AsNoTracking();
        if (q.IsActive.HasValue) query = query.Where(d => d.IsActive == q.IsActive);
        if (q.Type.HasValue) query = query.Where(d => d.Type == q.Type);
        if (q.Scope.HasValue) query = query.Where(d => d.Scope == q.Scope);
        if (q.From.HasValue) query = query.Where(d => d.CreatedAt >= q.From);
        if (q.To.HasValue) query = query.Where(d => d.CreatedAt < q.To);
        if (!string.IsNullOrWhiteSpace(q.SearchCode))
        {
            var search = q.SearchCode.Trim().ToUpperInvariant();
            query = query.Where(d => d.NormalizedCode!.Contains(search) || d.Name.Contains(search));
        }
        if (q.Available.HasValue)
            query = query.Where(d => q.Available == (d.IsActive && (d.StartsAt == null || d.StartsAt <= now)
                && (d.EndsAt == null || d.EndsAt > now) && (d.GlobalLimit == null ||
                (db.DiscountRedemptions.Count(r => r.DiscountId == d.Id && (r.Status == RedemptionStatus.Redeemed ||
                    r.Status == RedemptionStatus.Reserved && r.ReservedUntil > now)) < d.GlobalLimit &&
                 d.UsageCount + db.DiscountRedemptions.Count(r => r.DiscountId == d.Id && r.AppliedAt != null &&
                    (r.Status == RedemptionStatus.Redeemed || r.Status == RedemptionStatus.Reserved && r.ReservedUntil > now)) < d.GlobalLimit))));
        var page = Math.Clamp(q.Page, 1, 10000000);
        var size = Math.Clamp(q.PageSize, 1, 100);
        var count = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
            .Skip((page - 1) * size).Take(size).WithUsage(db, now).ToListAsync(ct);
        return new PagedResult<AdminDiscountDto>(rows.Select(Map).ToArray(), count, page, size);
    }

    public async Task<Result<AdminDiscountDto>> GetByIdAsync(Guid id, CancellationToken ct)
    {
        var row = await db.Discounts.AsNoTracking().Where(x => x.Id == id).WithUsage(db, clock.UtcNowOffset).SingleOrDefaultAsync(ct);
        return row == null ? Missing : Map(row);
    }

    private static CreateDiscountRequest Merge(AdminDiscountDto d, DiscountPatch p)
    {
        bool replace = p.Scope != null && p.Scope != d.Scope || p.CourseIds != null || p.PlanIds != null ||
            p.CohortIds != null || p.PackageIds != null;
        return new(p.Code ?? d.Code, p.Name ?? d.Name, p.Type ?? d.Type, p.Value ?? d.Value, p.Scope ?? d.Scope,
            null, p.GlobalLimit ?? (p.ClearLimits ? null : d.GlobalLimit),
            p.PerStudentLimit ?? (p.ClearLimits ? null : d.PerUserLimit),
            p.StartsAt ?? (p.ClearDates ? null : d.StartsAt), p.EndsAt ?? (p.ClearDates ? null : d.EndsAt),
            p.IsActive ?? d.IsActive, p.Stacking ?? d.Stacking,
            MaxDiscountAmount: p.MaxDiscountAmount ?? (p.ClearCap ? null : d.MaxDiscountAmount),
            EligibleStudentIds: p.EligibleStudentIds ?? (p.ClearAudience ? null : d.EligibleStudentIds),
            CourseIds: replace ? p.CourseIds : d.CourseIds, PlanIds: replace ? p.PlanIds : d.PlanIds,
            CohortIds: replace ? p.CohortIds : d.CohortIds, PackageIds: replace ? p.PackageIds : d.PackageIds);
    }

    public Task<Result<AdminDiscountDto>> SaveAsync(Guid? id, CreateDiscountRequest? input, DiscountPatch? patch,
        CancellationToken ct) => db.WriteAsync<AdminDiscountDto>(async () =>
    {
        var now = clock.UtcNowOffset;
        var row = id == null ? new PromotionUsage(new(), 0, 0, 0, 0) :
            await db.Discounts.Where(d => d.Id == id).WithUsage(db, now).SingleOrDefaultAsync(ct);
        if (row == null) return Missing;
        var d = row.Discount;
        if ((patch != null || input?.Version != null) && Convert.ToBase64String(d.RowVersion) != (patch?.Version ?? input?.Version))
            return Error.Conflict("Discount.Stale", "");
        // Toggling a historical promotion must still work after a target account or course is retired.
        if (patch?.IsActive is bool enabled && patch == new DiscountPatch(patch.Version, IsActive: enabled))
        {
            d.IsActive = enabled;
            await db.SaveChangesAsync(ct);
            return Map(row);
        }
        var x = patch == null ? input! : Merge(Map(row), patch);
        var validation = await validator.ValidateAsync(x, ct);
        if (!validation.IsValid) return Error.Validation("Discount.Invalid", validation.Errors[0].PropertyName);

        var code = x.Code?.Trim().ToUpperInvariant();
        if (code != null && await db.Discounts.AnyAsync(y => y.Id != d.Id && y.NormalizedCode == code, ct))
            return Error.Conflict("Discount.CodeConflict", "");
        var limit = x.PerStudentLimit ?? x.PerUserLimit;
        if (row.Committed > x.GlobalLimit || limit.HasValue && await db.Committed(now).Where(y => y.DiscountId == d.Id)
                .GroupBy(y => y.StudentId).AnyAsync(g => g.Count() > limit.Value, ct))
            return Error.Conflict("Discount.Committed", "");

        var sets = new Dictionary<DiscountScope, Guid[]?> {
            [DiscountScope.Course] = x.CourseIds, [DiscountScope.Plan] = x.PlanIds,
            [DiscountScope.Package] = x.PackageIds, [DiscountScope.Cohort] = x.CohortIds };
        var ids = sets.GetValueOrDefault(x.Scope) ?? (x.ScopeEntityId is Guid single ? [single] : Array.Empty<Guid>());
        if (sets.Any(pair => pair.Value != null && pair.Key != x.Scope) ||
            (x.Scope == DiscountScope.All) != (ids.Length == 0) ||
            x.ScopeEntityId.HasValue && (ids.Length != 1 || ids[0] != x.ScopeEntityId))
            return Error.Validation("Discount.Target", "Scope");
        var count = x.Scope switch
        {
            DiscountScope.Plan => await db.PricingPlans.CountAsync(y => ids.Contains(y.Id), ct),
            DiscountScope.Course => await db.Courses.CountAsync(y => ids.Contains(y.Id), ct),
            DiscountScope.Package => await db.Packages.CountAsync(y => ids.Contains(y.Id), ct),
            DiscountScope.Cohort => await db.Cohorts.CountAsync(y => ids.Contains(y.Id), ct),
            _ => 0
        };
        if (count != ids.Length) return Error.Validation("Discount.Target", "Scope");
        var students = x.EligibleStudentIds ?? [];
        if (students.Length > 0 && students.Length != await db.ActiveStudents().CountAsync(y => students.Contains(y), ct))
            return Error.Validation("Discount.Audience", "EligibleStudentIds");

        d.Code = code;
        d.Name = x.Name.Trim();
        d.Type = x.Type;
        d.Scope = x.Scope;
        d.ScopeEntityId = ids.Length == 1 ? ids[0] : null;
        d.GlobalLimit = x.GlobalLimit;
        d.PerUserLimit = limit;
        d.MaxDiscountAmount = x.MaxDiscountAmount;
        d.IsActive = x.IsActive;
        d.Stacking = x.Stacking;
        d.Value = x.Value;
        d.StartsAt = x.StartsAt?.ToUniversalTime();
        d.EndsAt = x.EndsAt?.ToUniversalTime();
        d.Targets.Clear();
        foreach (var target in ids)
            d.Targets.Add(new() { Id = Guid.Empty, CourseId = x.Scope == DiscountScope.Course ? target : null,
                PlanId = x.Scope == DiscountScope.Plan ? target : null, CohortId = x.Scope == DiscountScope.Cohort ? target : null,
                PackageId = x.Scope == DiscountScope.Package ? target : null });
        d.Students.RemoveAll(y => !students.Contains(y.StudentId));
        foreach (var student in students.Except(d.Students.Select(y => y.StudentId)))
            d.Students.Add(new() { StudentId = student });
        if (id == null) db.Discounts.Add(d);
        else d.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
        return Map(row);
    }, ct);

    public async Task<Result> DeleteAsync(Guid id, CancellationToken ct) =>
        await db.WriteAsync<bool>(async () =>
        {
            var discount = await db.Discounts.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (discount == null) return Missing;
            db.Discounts.Remove(discount);
            return true;
        }, ct);

    public async Task<Result<PromotionStatistics>> StatsAsync(Guid id, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct)
    {
        var summary = await GetByIdAsync(id, ct);
        if (summary.IsFailure) return summary.Error;
        var d = summary.Value;
        var uses = db.DiscountRedemptions.Where(x => x.DiscountId == id && x.Status == RedemptionStatus.Redeemed);
        var students = await uses.Select(x => x.StudentId).Distinct().CountAsync(ct);
        if (from != null) uses = uses.Where(x => x.RedeemedAt >= from);
        if (to != null) uses = uses.Where(x => x.RedeemedAt < to);
        // Attribute each purchase once across stacked promotions, using the original snapshot, even after edits.
        var purchases = await db.Enrollments.IgnoreQueryFilters().Where(e => uses.Any(x => x.EnrollmentId == e.Id))
            .Select(e => new
            {
                Snapshot = e.SnapshotPriceData,
                Net = e.Payments.Where(p => p.Status == Domain.Enrollments.PaymentStatus.Completed).Sum(p => p.Amount),
                Refunded = e.Payments.Where(p => p.Status == Domain.Enrollments.PaymentStatus.Refunded).Sum(p => p.Amount)
            }).ToListAsync(ct);
        decimal sales = 0, refunds = 0, savings = 0;
        foreach (var purchase in purchases)
        {
            var applied = purchase.Snapshot.Applied.OrderBy(x => x.Id).ToArray();
            decimal remaining = applied.Sum(x => x.AmountOff);
            decimal net = purchase.Net, refunded = purchase.Refunded;
            foreach (var item in applied)
            {
                decimal share = remaining == 0 ? 1 : item.AmountOff / remaining;
                var netPart = Domain.Pricing.MoneyMath.Round2(share * net);
                var refundPart = Domain.Pricing.MoneyMath.Round2(share * refunded);
                if (item.Id == id)
                {
                    savings += item.AmountOff;
                    sales += netPart;
                    refunds += refundPart;
                    break;
                }
                remaining -= item.AmountOff;
                net -= netPart;
                refunded -= refundPart;
            }
        }
        return new PromotionStatistics(d.UsageCount, d.Reserved,
            d.GlobalLimit.HasValue ? Math.Max(0, d.GlobalLimit.Value - d.UsageCount - d.Reserved) : null,
            students, purchases.Count, savings, sales, refunds, "EGP");
    }

    public async Task<Result<PagedResult<RedemptionDto>>> HistoryAsync(Guid id, RedemptionStatus? status,
        DateTimeOffset? from, DateTimeOffset? to, int page, int pageSize, CancellationToken ct)
    {
        if (!await db.Discounts.AnyAsync(d => d.Id == id, ct)) return Missing;
        var q = db.DiscountRedemptions.Where(x => x.DiscountId == id);
        if (status != null) q = q.Where(x => x.Status == status);
        if (from != null) q = q.Where(x => (x.AppliedAt ?? x.RedeemedAt) >= from);
        if (to != null) q = q.Where(x => (x.AppliedAt ?? x.RedeemedAt) < to);
        page = Math.Clamp(page, 1, 10000000);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var count = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(x => x.AppliedAt ?? x.RedeemedAt).ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).Select(x => new RedemptionDto(x.Id, x.StudentId, x.RequestId,
                x.EnrollmentId, x.Status, x.Code, x.Savings, x.AppliedAt ?? x.RedeemedAt,
                x.Status == RedemptionStatus.Redeemed ? x.RedeemedAt : null, x.ReservedUntil, x.ReleasedAt)).ToListAsync(ct);
        return new PagedResult<RedemptionDto>(rows, count, page, pageSize);
    }
}

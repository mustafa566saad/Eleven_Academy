namespace Eleven.Domain.Pricing;

public static class DiscountEligibility
{
    public static DiscountRejectionReason? Evaluate(
        DiscountInput d,
        DiscountUsage usage,
        IReadOnlyList<string> couponCodes,
        DateTimeOffset asOf)
    {
        // 1. !IsActive -> Inactive
        if (!d.IsActive)
        {
            return DiscountRejectionReason.Inactive;
        }

        // 2. Code is not null: couponCodes empty -> CouponRequired; no case-insensitive trimmed match -> CodeMismatch.
        // (Discounts with no code are automatic and skip this step.)
        if (d.Code is not null)
        {
            var codes = couponCodes ?? [];
            if (codes.Count == 0)
            {
                return DiscountRejectionReason.CouponRequired;
            }

            var trimmedExpected = d.Code.Trim();
            var matches = codes.Any(c => c is not null && string.Equals(c.Trim(), trimmedExpected, StringComparison.OrdinalIgnoreCase));
            if (!matches)
            {
                return DiscountRejectionReason.CodeMismatch;
            }
        }

        // 3. StartsAt != null and asOf < StartsAt -> NotStarted
        if (d.StartsAt.HasValue && asOf < d.StartsAt.Value)
        {
            return DiscountRejectionReason.NotStarted;
        }

        // 4. EndsAt != null and asOf > EndsAt -> Expired (window is inclusive at both ends)
        if (d.EndsAt.HasValue && asOf > d.EndsAt.Value)
        {
            return DiscountRejectionReason.Expired;
        }

        var effectiveUsage = usage ?? new DiscountUsage(0, 0);

        // 5. GlobalLimit != null and usage.GlobalUsed >= GlobalLimit -> GlobalLimitReached
        if (d.GlobalLimit.HasValue && effectiveUsage.GlobalUsed >= d.GlobalLimit.Value)
        {
            return DiscountRejectionReason.GlobalLimitReached;
        }

        // 6. PerUserLimit != null and usage.UserUsed >= PerUserLimit -> UserLimitReached
        if (d.PerUserLimit.HasValue && effectiveUsage.UserUsed >= d.PerUserLimit.Value)
        {
            return DiscountRejectionReason.UserLimitReached;
        }

        return null;
    }
}


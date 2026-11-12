namespace Eleven.Domain.Pricing;

public static class PricingCalculationService
{
    public const string DefaultCurrency = "EGP";

    public static PriceBreakdown Calculate(PricingInput input)
    {
        if (input is null)
        {
            throw new ArgumentNullException(nameof(input));
        }

        if (input.BasePrice < 0m)
        {
            throw new ArgumentException("BasePrice cannot be negative.", nameof(input));
        }

        if (input.Plan is null)
        {
            throw new ArgumentException("Plan configuration is required.", nameof(input));
        }

        if (input.Plan.Type == PricingPlanType.Full && input.Plan.InstallmentsCount != 1)
        {
            throw new ArgumentException("Full plan must have exactly 1 installment.", nameof(input));
        }

        if (input.Plan.Type == PricingPlanType.Monthly && input.Plan.InstallmentsCount < 2)
        {
            throw new ArgumentException("Monthly plan must have at least 2 installments.", nameof(input));
        }

        decimal subtotal = MoneyMath.Round2(input.BasePrice);
        var discounts = input.Discounts ?? [];
        var couponCodes = input.CouponCodes ?? [];
        var usageMap = input.Usage;

        var rejectedMap = new Dictionary<Guid, DiscountRejectionReason>();
        var eligible = new List<DiscountInput>();

        // 1. Run DiscountEligibility on every discount; collect Rejected with reasons.
        foreach (var d in discounts)
        {
            var usage = usageMap != null && usageMap.TryGetValue(d.Id, out var u) ? u : new DiscountUsage(0, 0);
            var rejection = DiscountEligibility.Evaluate(d, usage, couponCodes, input.AsOf);
            if (rejection.HasValue)
            {
                rejectedMap[d.Id] = rejection.Value;
            }
            else
            {
                eligible.Add(d);
            }
        }

        // 2. Selection among eligible discounts:
        // if there are no Exclusive ones, take all Stackable.
        // If there are Exclusive ones, compare (a) the best single Exclusive discount (largest AmountOff on the subtotal)
        // versus (b) all Stackable combined; take whichever gives the larger total discount (ties: prefer the stackable set).
        // The discounts not chosen are Rejected with NotStackable.
        var exclusive = eligible.Where(d => d.Stacking == StackingPolicy.Exclusive).ToList();
        var stackable = eligible.Where(d => d.Stacking == StackingPolicy.Stackable).ToList();

        List<DiscountInput> chosenDiscounts;

        if (exclusive.Count == 0)
        {
            chosenDiscounts = stackable;
        }
        else
        {
            // Evaluate each exclusive discount's amount off on Subtotal
            DiscountInput bestExclusive = exclusive[0];
            decimal bestExclusiveAmount = -1m;

            // Sort deterministic: largest AmountOff, then Id
            foreach (var ex in exclusive.OrderBy(e => e.Id))
            {
                var (exTotal, _) = ApplyDiscounts([ex], subtotal);
                decimal exAmountOff = MoneyMath.Round2(subtotal - exTotal);
                if (exAmountOff > bestExclusiveAmount)
                {
                    bestExclusiveAmount = exAmountOff;
                    bestExclusive = ex;
                }
            }

            var (stackableTotal, _) = ApplyDiscounts(stackable, subtotal);
            decimal stackableAmountOff = MoneyMath.Round2(subtotal - stackableTotal);

            bool chooseExclusive = stackable.Count == 0 || bestExclusiveAmount > stackableAmountOff;

            if (chooseExclusive)
            {
                chosenDiscounts = [bestExclusive];
                foreach (var ex in exclusive.Where(e => e.Id != bestExclusive.Id))
                {
                    rejectedMap[ex.Id] = DiscountRejectionReason.NotStackable;
                }
                foreach (var st in stackable)
                {
                    rejectedMap[st.Id] = DiscountRejectionReason.NotStackable;
                }
            }
            else
            {
                chosenDiscounts = stackable;
                foreach (var ex in exclusive)
                {
                    rejectedMap[ex.Id] = DiscountRejectionReason.NotStackable;
                }
            }
        }

        // 3. Apply chosen discounts
        var (total, applied) = ApplyDiscounts(chosenDiscounts, subtotal);
        decimal discountTotal = MoneyMath.Round2(subtotal - total);

        // Sort rejected deterministic by Id
        var rejected = discounts
            .Where(d => rejectedMap.ContainsKey(d.Id))
            .Select(d => new RejectedDiscount(d.Id, rejectedMap[d.Id]))
            .OrderBy(r => r.Id)
            .ToList();

        // 4. Installments
        IReadOnlyList<decimal> installments = input.Plan.Type == PricingPlanType.Full
            ? [total]
            : InstallmentSplitter.Split(total, input.Plan.InstallmentsCount);

        return new PriceBreakdown(
            Subtotal: subtotal,
            Applied: applied,
            Rejected: rejected,
            DiscountTotal: discountTotal,
            Total: total,
            PlanType: input.Plan.Type,
            Installments: installments,
            Currency: DefaultCurrency);
    }

    private static (decimal Total, IReadOnlyList<AppliedDiscount> Applied) ApplyDiscounts(
        IReadOnlyList<DiscountInput> discounts,
        decimal subtotal)
    {
        var applied = new List<AppliedDiscount>();
        decimal runningTotal = subtotal;

        // Percentage discounts first, sorted by Value descending then Id
        var percentages = discounts
            .Where(d => d.Type == DiscountType.Percentage)
            .OrderByDescending(d => d.Value)
            .ThenBy(d => d.Id);

        foreach (var d in percentages)
        {
            if (runningTotal <= 0m)
            {
                applied.Add(new AppliedDiscount(d.Id, d.Code, d.Type, d.Value, 0m));
                continue;
            }

            decimal rawAmount = runningTotal * (d.Value / 100m);
            decimal amountOff = MoneyMath.Round2(rawAmount);
            if (amountOff > runningTotal)
            {
                amountOff = runningTotal;
            }

            runningTotal = MoneyMath.Round2(runningTotal - amountOff);
            applied.Add(new AppliedDiscount(d.Id, d.Code, d.Type, d.Value, amountOff));
        }

        // Then fixed amounts, sorted by Value descending then Id
        var fixedDiscounts = discounts
            .Where(d => d.Type == DiscountType.FixedAmount)
            .OrderByDescending(d => d.Value)
            .ThenBy(d => d.Id);

        foreach (var d in fixedDiscounts)
        {
            if (runningTotal <= 0m)
            {
                applied.Add(new AppliedDiscount(d.Id, d.Code, d.Type, d.Value, 0m));
                continue;
            }

            decimal amountOff = MoneyMath.Round2(d.Value);
            if (amountOff > runningTotal)
            {
                amountOff = runningTotal;
            }

            runningTotal = MoneyMath.Round2(runningTotal - amountOff);
            applied.Add(new AppliedDiscount(d.Id, d.Code, d.Type, d.Value, amountOff));
        }

        decimal total = Math.Max(0m, MoneyMath.Round2(runningTotal));
        return (total, applied);
    }
}

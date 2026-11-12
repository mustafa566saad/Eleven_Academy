using Eleven.Domain.Pricing;
using FluentAssertions;
using Xunit;

namespace Eleven.Domain.Tests.Pricing;

public class PricingCalculationServiceTests
{
    private static readonly DateTimeOffset DefaultAsOf = new(2026, 11, 12, 12, 0, 0, TimeSpan.Zero);

    private static DiscountInput CreateDiscount(
        Guid? id = null,
        string? code = null,
        DiscountType type = DiscountType.Percentage,
        decimal value = 10m,
        StackingPolicy stacking = StackingPolicy.Stackable,
        bool isActive = true,
        DateTimeOffset? startsAt = null,
        DateTimeOffset? endsAt = null,
        int? globalLimit = null,
        int? perUserLimit = null)
    {
        return new DiscountInput(
            Id: id ?? Guid.NewGuid(),
            Code: code,
            Type: type,
            Value: value,
            Stacking: stacking,
            IsActive: isActive,
            StartsAt: startsAt,
            EndsAt: endsAt,
            GlobalLimit: globalLimit,
            PerUserLimit: perUserLimit);
    }

    [Fact]
    public void Calculate_SinglePercentageDiscount_AppliesCorrectly()
    {
        var discount = CreateDiscount(type: DiscountType.Percentage, value: 10m);
        var input = new PricingInput(
            BasePrice: 1000m,
            Plan: new PlanConfig(PricingPlanType.Full, 1),
            Discounts: [discount],
            Usage: new Dictionary<Guid, DiscountUsage>(),
            CouponCodes: [],
            AsOf: DefaultAsOf);

        var result = PricingCalculationService.Calculate(input);

        result.Subtotal.Should().Be(1000.00m);
        result.DiscountTotal.Should().Be(100.00m);
        result.Total.Should().Be(900.00m);
        result.Applied.Should().ContainSingle();
        result.Applied[0].AmountOff.Should().Be(100.00m);
        result.Rejected.Should().BeEmpty();
        result.Installments.Should().Equal(900.00m);
    }

    [Fact]
    public void Calculate_SingleFixedDiscount_AppliesCorrectly()
    {
        var discount = CreateDiscount(type: DiscountType.FixedAmount, value: 150m);
        var input = new PricingInput(
            BasePrice: 1000m,
            Plan: new PlanConfig(PricingPlanType.Full, 1),
            Discounts: [discount],
            Usage: new Dictionary<Guid, DiscountUsage>(),
            CouponCodes: [],
            AsOf: DefaultAsOf);

        var result = PricingCalculationService.Calculate(input);

        result.Subtotal.Should().Be(1000.00m);
        result.DiscountTotal.Should().Be(150.00m);
        result.Total.Should().Be(850.00m);
        result.Applied.Should().ContainSingle();
        result.Applied[0].AmountOff.Should().Be(150.00m);
    }

    [Fact]
    public void Calculate_OneHundredPercentDiscount_ResultsInFreeTotal()
    {
        var discount = CreateDiscount(type: DiscountType.Percentage, value: 100m);
        var input = new PricingInput(
            BasePrice: 1000m,
            Plan: new PlanConfig(PricingPlanType.Full, 1),
            Discounts: [discount],
            Usage: new Dictionary<Guid, DiscountUsage>(),
            CouponCodes: [],
            AsOf: DefaultAsOf);

        var result = PricingCalculationService.Calculate(input);

        result.Total.Should().Be(0m);
        result.DiscountTotal.Should().Be(1000.00m);
        result.Applied.Should().ContainSingle();
        result.Applied[0].AmountOff.Should().Be(1000.00m);
    }

    [Fact]
    public void Calculate_FixedGreaterThanPrice_FloorsTotalAtZeroAndCapsAmountOff()
    {
        var discount = CreateDiscount(type: DiscountType.FixedAmount, value: 1200m);
        var input = new PricingInput(
            BasePrice: 1000m,
            Plan: new PlanConfig(PricingPlanType.Full, 1),
            Discounts: [discount],
            Usage: new Dictionary<Guid, DiscountUsage>(),
            CouponCodes: [],
            AsOf: DefaultAsOf);

        var result = PricingCalculationService.Calculate(input);

        result.Total.Should().Be(0m);
        result.DiscountTotal.Should().Be(1000.00m);
        result.Applied[0].AmountOff.Should().Be(1000.00m);
    }

    [Fact]
    public void Calculate_TwoPercentagesStacked_AppliesDescendingOnRunningTotal()
    {
        // 10% and 20% on 1000 -> 20% first (200 off -> 800), 10% second (80 off -> 720)
        var d1 = CreateDiscount(id: Guid.NewGuid(), type: DiscountType.Percentage, value: 10m);
        var d2 = CreateDiscount(id: Guid.NewGuid(), type: DiscountType.Percentage, value: 20m);
        var input = new PricingInput(
            BasePrice: 1000m,
            Plan: new PlanConfig(PricingPlanType.Full, 1),
            Discounts: [d1, d2],
            Usage: new Dictionary<Guid, DiscountUsage>(),
            CouponCodes: [],
            AsOf: DefaultAsOf);

        var result = PricingCalculationService.Calculate(input);

        result.Subtotal.Should().Be(1000.00m);
        result.DiscountTotal.Should().Be(280.00m);
        result.Total.Should().Be(720.00m);
        result.Applied.Should().HaveCount(2);
        result.Applied[0].Value.Should().Be(20m);
        result.Applied[0].AmountOff.Should().Be(200.00m);
        result.Applied[1].Value.Should().Be(10m);
        result.Applied[1].AmountOff.Should().Be(80.00m);
    }

    [Fact]
    public void Calculate_PercentageAndFixedStacked_AppliesPercentageFirstThenFixed()
    {
        var dPercentage = CreateDiscount(type: DiscountType.Percentage, value: 10m);
        var dFixed = CreateDiscount(type: DiscountType.FixedAmount, value: 50m);
        var input = new PricingInput(
            BasePrice: 1000m,
            Plan: new PlanConfig(PricingPlanType.Full, 1),
            Discounts: [dFixed, dPercentage],
            Usage: new Dictionary<Guid, DiscountUsage>(),
            CouponCodes: [],
            AsOf: DefaultAsOf);

        var result = PricingCalculationService.Calculate(input);

        // 10% on 1000 = 100 off (running: 900), then 50 fixed off = 850 total
        result.Total.Should().Be(850.00m);
        result.DiscountTotal.Should().Be(150.00m);
        result.Applied[0].Type.Should().Be(DiscountType.Percentage);
        result.Applied[0].AmountOff.Should().Be(100.00m);
        result.Applied[1].Type.Should().Be(DiscountType.FixedAmount);
        result.Applied[1].AmountOff.Should().Be(50.00m);
    }

    [Fact]
    public void Calculate_ExclusiveVsStackable_WhenExclusiveIsBetter_SelectsExclusive()
    {
        var exclusive = CreateDiscount(type: DiscountType.FixedAmount, value: 300m, stacking: StackingPolicy.Exclusive);
        var stack1 = CreateDiscount(type: DiscountType.Percentage, value: 10m, stacking: StackingPolicy.Stackable);
        var stack2 = CreateDiscount(type: DiscountType.Percentage, value: 10m, stacking: StackingPolicy.Stackable);

        var input = new PricingInput(
            BasePrice: 1000m,
            Plan: new PlanConfig(PricingPlanType.Full, 1),
            Discounts: [stack1, exclusive, stack2],
            Usage: new Dictionary<Guid, DiscountUsage>(),
            CouponCodes: [],
            AsOf: DefaultAsOf);

        var result = PricingCalculationService.Calculate(input);

        result.DiscountTotal.Should().Be(300.00m);
        result.Applied.Should().ContainSingle(a => a.Id == exclusive.Id);
        result.Rejected.Should().HaveCount(2);
        result.Rejected.Should().OnlyContain(r => r.Reason == DiscountRejectionReason.NotStackable);
    }

    [Fact]
    public void Calculate_ExclusiveVsStackable_WhenStackableIsBetter_SelectsStackable()
    {
        var exclusive = CreateDiscount(type: DiscountType.FixedAmount, value: 100m, stacking: StackingPolicy.Exclusive);
        var stack1 = CreateDiscount(type: DiscountType.Percentage, value: 20m, stacking: StackingPolicy.Stackable);
        var stack2 = CreateDiscount(type: DiscountType.FixedAmount, value: 50m, stacking: StackingPolicy.Stackable);

        var input = new PricingInput(
            BasePrice: 1000m,
            Plan: new PlanConfig(PricingPlanType.Full, 1),
            Discounts: [exclusive, stack1, stack2],
            Usage: new Dictionary<Guid, DiscountUsage>(),
            CouponCodes: [],
            AsOf: DefaultAsOf);

        var result = PricingCalculationService.Calculate(input);

        // 20% on 1000 = 200, 50 fixed = 250 off > 100 off
        result.DiscountTotal.Should().Be(250.00m);
        result.Applied.Should().HaveCount(2);
        result.Rejected.Should().ContainSingle(r => r.Id == exclusive.Id && r.Reason == DiscountRejectionReason.NotStackable);
    }

    [Fact]
    public void Calculate_ExclusiveVsStackable_WhenTie_PrefersStackableSet()
    {
        var exclusive = CreateDiscount(type: DiscountType.FixedAmount, value: 200m, stacking: StackingPolicy.Exclusive);
        var stackable = CreateDiscount(type: DiscountType.FixedAmount, value: 200m, stacking: StackingPolicy.Stackable);

        var input = new PricingInput(
            BasePrice: 1000m,
            Plan: new PlanConfig(PricingPlanType.Full, 1),
            Discounts: [exclusive, stackable],
            Usage: new Dictionary<Guid, DiscountUsage>(),
            CouponCodes: [],
            AsOf: DefaultAsOf);

        var result = PricingCalculationService.Calculate(input);

        result.DiscountTotal.Should().Be(200.00m);
        result.Applied.Should().ContainSingle(a => a.Id == stackable.Id);
        result.Rejected.Should().ContainSingle(r => r.Id == exclusive.Id && r.Reason == DiscountRejectionReason.NotStackable);
    }

    [Fact]
    public void Calculate_MultipleExclusiveDiscountsWithNoStackable_SelectsBestExclusive()
    {
        var ex1 = CreateDiscount(type: DiscountType.FixedAmount, value: 150m, stacking: StackingPolicy.Exclusive);
        var ex2 = CreateDiscount(type: DiscountType.FixedAmount, value: 250m, stacking: StackingPolicy.Exclusive);

        var input = new PricingInput(
            BasePrice: 1000m,
            Plan: new PlanConfig(PricingPlanType.Full, 1),
            Discounts: [ex1, ex2],
            Usage: new Dictionary<Guid, DiscountUsage>(),
            CouponCodes: [],
            AsOf: DefaultAsOf);

        var result = PricingCalculationService.Calculate(input);

        result.DiscountTotal.Should().Be(250.00m);
        result.Applied.Should().ContainSingle(a => a.Id == ex2.Id);
        result.Rejected.Should().ContainSingle(r => r.Id == ex1.Id && r.Reason == DiscountRejectionReason.NotStackable);
    }

    [Fact]
    public void Calculate_EveryRejectionReason_AppearsInRejectedList()
    {
        var dInactive = CreateDiscount(isActive: false);
        var dCouponRequired = CreateDiscount(code: "COUPON1");
        var dCodeMismatch = CreateDiscount(code: "COUPON2");
        var dNotStarted = CreateDiscount(startsAt: DefaultAsOf.AddDays(2));
        var dExpired = CreateDiscount(endsAt: DefaultAsOf.AddDays(-2));
        var dGlobalLimit = CreateDiscount(globalLimit: 5);
        var dUserLimit = CreateDiscount(perUserLimit: 2);
        var dExclusive1 = CreateDiscount(type: DiscountType.FixedAmount, value: 100m, stacking: StackingPolicy.Exclusive);
        var dExclusive2 = CreateDiscount(type: DiscountType.FixedAmount, value: 200m, stacking: StackingPolicy.Exclusive);

        var usage = new Dictionary<Guid, DiscountUsage>
        {
            [dGlobalLimit.Id] = new(GlobalUsed: 5, UserUsed: 0),
            [dUserLimit.Id] = new(GlobalUsed: 0, UserUsed: 2)
        };

        var inputWithCodes = new PricingInput(
            BasePrice: 1000m,
            Plan: new PlanConfig(PricingPlanType.Full, 1),
            Discounts:
            [
                dInactive,
                dCodeMismatch,
                dNotStarted,
                dExpired,
                dGlobalLimit,
                dUserLimit,
                dExclusive1,
                dExclusive2
            ],
            Usage: usage,
            CouponCodes: ["COUPON_OTHER"],
            AsOf: DefaultAsOf);

        var resultWithCodes = PricingCalculationService.Calculate(inputWithCodes);

        var inputWithoutCodes = new PricingInput(
            BasePrice: 1000m,
            Plan: new PlanConfig(PricingPlanType.Full, 1),
            Discounts: [dCouponRequired],
            Usage: usage,
            CouponCodes: [],
            AsOf: DefaultAsOf);

        var resultWithoutCodes = PricingCalculationService.Calculate(inputWithoutCodes);

        var allReasons = resultWithCodes.Rejected.Concat(resultWithoutCodes.Rejected)
            .Select(r => r.Reason)
            .ToHashSet();

        foreach (var reason in Enum.GetValues<DiscountRejectionReason>())
        {
            allReasons.Should().Contain(reason);
        }
    }

    [Fact]
    public void Calculate_NoDiscounts_ReturnsBasePriceAndEmptyLists()
    {
        var input = new PricingInput(
            BasePrice: 1000m,
            Plan: new PlanConfig(PricingPlanType.Full, 1),
            Discounts: [],
            Usage: new Dictionary<Guid, DiscountUsage>(),
            CouponCodes: [],
            AsOf: DefaultAsOf);

        var result = PricingCalculationService.Calculate(input);

        result.Subtotal.Should().Be(1000.00m);
        result.DiscountTotal.Should().Be(0m);
        result.Total.Should().Be(1000.00m);
        result.Applied.Should().BeEmpty();
        result.Rejected.Should().BeEmpty();
        result.Installments.Should().Equal(1000.00m);
        result.Currency.Should().Be("EGP");
    }

    [Fact]
    public void Calculate_FullVsMonthlyWithRemainder_SplitsCorrectly()
    {
        var fullInput = new PricingInput(
            BasePrice: 1000m,
            Plan: new PlanConfig(PricingPlanType.Full, 1),
            Discounts: [],
            Usage: new Dictionary<Guid, DiscountUsage>(),
            CouponCodes: [],
            AsOf: DefaultAsOf);

        var fullResult = PricingCalculationService.Calculate(fullInput);
        fullResult.Installments.Should().Equal(1000.00m);

        var monthlyInput = new PricingInput(
            BasePrice: 1000m,
            Plan: new PlanConfig(PricingPlanType.Monthly, 3),
            Discounts: [],
            Usage: new Dictionary<Guid, DiscountUsage>(),
            CouponCodes: [],
            AsOf: DefaultAsOf);

        var monthlyResult = PricingCalculationService.Calculate(monthlyInput);
        monthlyResult.Installments.Should().Equal(333.33m, 333.33m, 333.34m);
    }

    [Fact]
    public void Calculate_MonthlyWithTotalZero_ReturnsZeroInstallments()
    {
        var discount = CreateDiscount(type: DiscountType.Percentage, value: 100m);
        var input = new PricingInput(
            BasePrice: 1000m,
            Plan: new PlanConfig(PricingPlanType.Monthly, 3),
            Discounts: [discount],
            Usage: new Dictionary<Guid, DiscountUsage>(),
            CouponCodes: [],
            AsOf: DefaultAsOf);

        var result = PricingCalculationService.Calculate(input);

        result.Total.Should().Be(0m);
        result.Installments.Should().Equal(0.00m, 0.00m, 0.00m);
    }

    [Theory]
    [InlineData(-1, PricingPlanType.Full, 1)]
    [InlineData(1000, PricingPlanType.Full, 2)]
    [InlineData(1000, PricingPlanType.Full, 0)]
    [InlineData(1000, PricingPlanType.Monthly, 1)]
    [InlineData(1000, PricingPlanType.Monthly, 0)]
    public void Calculate_InvalidInputs_ThrowsArgumentException(decimal basePrice, PricingPlanType planType, int installments)
    {
        var input = new PricingInput(
            BasePrice: basePrice,
            Plan: new PlanConfig(planType, installments),
            Discounts: [],
            Usage: new Dictionary<Guid, DiscountUsage>(),
            CouponCodes: [],
            AsOf: DefaultAsOf);

        var act = () => PricingCalculationService.Calculate(input);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Calculate_NullInputOrPlan_ThrowsArgumentException()
    {
        var actNullInput = () => PricingCalculationService.Calculate(null!);
        actNullInput.Should().Throw<ArgumentException>();

        var actNullPlan = () => PricingCalculationService.Calculate(new PricingInput(100m, null!, [], new Dictionary<Guid, DiscountUsage>(), [], DefaultAsOf));
        actNullPlan.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Calculate_RoundingAtEachStep_MaintainsExactSubtotalMinusTotalSum()
    {
        var d1 = CreateDiscount(id: new Guid("00000000-0000-0000-0000-000000000001"), type: DiscountType.Percentage, value: 33.33m);
        var d2 = CreateDiscount(id: new Guid("00000000-0000-0000-0000-000000000002"), type: DiscountType.Percentage, value: 33.33m);

        var input = new PricingInput(
            BasePrice: 100m,
            Plan: new PlanConfig(PricingPlanType.Full, 1),
            Discounts: [d1, d2],
            Usage: new Dictionary<Guid, DiscountUsage>(),
            CouponCodes: [],
            AsOf: DefaultAsOf);

        var result = PricingCalculationService.Calculate(input);

        // Step 1: 100 * 0.3333 = 33.33 off, running = 66.67
        // Step 2: 66.67 * 0.3333 = 22.22111 -> Round2 gives 22.22 off, running = 44.45
        result.Subtotal.Should().Be(100.00m);
        result.Applied[0].AmountOff.Should().Be(33.33m);
        result.Applied[1].AmountOff.Should().Be(22.22m);
        result.Total.Should().Be(44.45m);
        result.DiscountTotal.Should().Be(55.55m);
        result.Applied.Sum(a => a.AmountOff).Should().Be(result.DiscountTotal);
    }

    [Fact]
    public void Calculate_Determinism_SameInputInDifferentOrderGivesIdenticalResult()
    {
        var d1 = CreateDiscount(id: new Guid("00000000-0000-0000-0000-000000000001"), type: DiscountType.Percentage, value: 15m);
        var d2 = CreateDiscount(id: new Guid("00000000-0000-0000-0000-000000000002"), type: DiscountType.Percentage, value: 25m);
        var d3 = CreateDiscount(id: new Guid("00000000-0000-0000-0000-000000000003"), type: DiscountType.FixedAmount, value: 50m);
        var d4 = CreateDiscount(id: new Guid("00000000-0000-0000-0000-000000000004"), type: DiscountType.FixedAmount, value: 30m);
        var dExpired = CreateDiscount(id: new Guid("00000000-0000-0000-0000-000000000005"), endsAt: DefaultAsOf.AddDays(-5));

        var inputA = new PricingInput(
            BasePrice: 1500m,
            Plan: new PlanConfig(PricingPlanType.Monthly, 4),
            Discounts: [d1, dExpired, d2, d3, d4],
            Usage: new Dictionary<Guid, DiscountUsage>(),
            CouponCodes: [],
            AsOf: DefaultAsOf);

        var inputB = new PricingInput(
            BasePrice: 1500m,
            Plan: new PlanConfig(PricingPlanType.Monthly, 4),
            Discounts: [d4, d3, d1, d2, dExpired],
            Usage: new Dictionary<Guid, DiscountUsage>(),
            CouponCodes: [],
            AsOf: DefaultAsOf);

        var resultA = PricingCalculationService.Calculate(inputA);
        var resultB = PricingCalculationService.Calculate(inputB);

        resultA.Should().BeEquivalentTo(resultB);
    }

    [Fact]
    public void Calculate_ExcessiveDiscountsWhenTotalAlreadyZero_CapsLaterDiscountsAtZero()
    {
        var d1 = CreateDiscount(type: DiscountType.Percentage, value: 100m);
        var d2 = CreateDiscount(type: DiscountType.Percentage, value: 50m);
        var d3 = CreateDiscount(type: DiscountType.FixedAmount, value: 100m);
        var d4 = CreateDiscount(type: DiscountType.FixedAmount, value: 50m);

        var input = new PricingInput(
            BasePrice: 500m,
            Plan: new PlanConfig(PricingPlanType.Full, 1),
            Discounts: [d1, d2, d3, d4],
            Usage: null!,
            CouponCodes: null!,
            AsOf: DefaultAsOf);

        var result = PricingCalculationService.Calculate(input);

        result.Total.Should().Be(0m);
        result.DiscountTotal.Should().Be(500.00m);
        result.Applied[0].AmountOff.Should().Be(500.00m);
        result.Applied[1].AmountOff.Should().Be(0m);
        result.Applied[2].AmountOff.Should().Be(0m);
        result.Applied[3].AmountOff.Should().Be(0m);
    }

    [Fact]
    public void Calculate_PercentageGreaterThan100_CapsAmountOffAtRunningTotal()
    {
        var d1 = CreateDiscount(type: DiscountType.Percentage, value: 150m);

        var input = new PricingInput(
            BasePrice: 200m,
            Plan: new PlanConfig(PricingPlanType.Full, 1),
            Discounts: [d1],
            Usage: new Dictionary<Guid, DiscountUsage>(),
            CouponCodes: [],
            AsOf: DefaultAsOf);

        var result = PricingCalculationService.Calculate(input);

        result.Total.Should().Be(0m);
        result.DiscountTotal.Should().Be(200.00m);
        result.Applied[0].AmountOff.Should().Be(200.00m);
    }

    [Fact]
    public void Calculate_NullDiscounts_HandlesGracefully()
    {
        var input = new PricingInput(
            BasePrice: 100m,
            Plan: new PlanConfig(PricingPlanType.Full, 1),
            Discounts: null!,
            Usage: new Dictionary<Guid, DiscountUsage>(),
            CouponCodes: [],
            AsOf: DefaultAsOf);

        var result = PricingCalculationService.Calculate(input);

        result.Subtotal.Should().Be(100.00m);
        result.Total.Should().Be(100.00m);
        result.Applied.Should().BeEmpty();
        result.Rejected.Should().BeEmpty();
    }
}

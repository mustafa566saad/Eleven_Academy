using Eleven.Domain.Pricing;
using FluentAssertions;
using Xunit;

namespace Eleven.Domain.Tests.Pricing;

public class DiscountEligibilityTests
{
    private static readonly DateTimeOffset DefaultAsOf = new(2026, 11, 12, 12, 0, 0, TimeSpan.Zero);

    private static DiscountInput CreateDiscount(
        bool isActive = true,
        string? code = null,
        DateTimeOffset? startsAt = null,
        DateTimeOffset? endsAt = null,
        int? globalLimit = null,
        int? perUserLimit = null)
    {
        return new DiscountInput(
            Id: Guid.NewGuid(),
            Code: code,
            Type: DiscountType.Percentage,
            Value: 10m,
            Stacking: StackingPolicy.Stackable,
            IsActive: isActive,
            StartsAt: startsAt,
            EndsAt: endsAt,
            GlobalLimit: globalLimit,
            PerUserLimit: perUserLimit);
    }

    [Fact]
    public void Evaluate_WhenAllConditionsMet_ReturnsNullEligible()
    {
        var discount = CreateDiscount(
            isActive: true,
            code: "SAVE10",
            startsAt: DefaultAsOf.AddDays(-1),
            endsAt: DefaultAsOf.AddDays(1),
            globalLimit: 100,
            perUserLimit: 2);

        var usage = new DiscountUsage(GlobalUsed: 10, UserUsed: 1);
        var result = DiscountEligibility.Evaluate(discount, usage, ["SAVE10"], DefaultAsOf);

        result.Should().BeNull();
    }

    [Fact]
    public void Evaluate_WhenDiscountIsInactive_ReturnsInactive()
    {
        var discount = CreateDiscount(isActive: false, code: "SAVE10");

        var result = DiscountEligibility.Evaluate(discount, new DiscountUsage(0, 0), ["SAVE10"], DefaultAsOf);

        result.Should().Be(DiscountRejectionReason.Inactive);
    }

    [Fact]
    public void Evaluate_WhenCodeRequiredButCouponCodesEmpty_ReturnsCouponRequired()
    {
        var discount = CreateDiscount(code: "SAVE10");

        var result = DiscountEligibility.Evaluate(discount, new DiscountUsage(0, 0), [], DefaultAsOf);

        result.Should().Be(DiscountRejectionReason.CouponRequired);
    }

    [Fact]
    public void Evaluate_WhenCodeRequiredButCodesDoNotMatch_ReturnsCodeMismatch()
    {
        var discount = CreateDiscount(code: "SAVE10");

        var result = DiscountEligibility.Evaluate(discount, new DiscountUsage(0, 0), ["OTHER20", "WRONG"], DefaultAsOf);

        result.Should().Be(DiscountRejectionReason.CodeMismatch);
    }

    [Fact]
    public void Evaluate_WhenCodeMatchesCaseInsensitiveAndWhitespaceTrimmed_ReturnsEligible()
    {
        var discount = CreateDiscount(code: " save10 ");

        var result = DiscountEligibility.Evaluate(discount, new DiscountUsage(0, 0), ["  SAVE10  "], DefaultAsOf);

        result.Should().BeNull();
    }

    [Fact]
    public void Evaluate_WhenMultipleCouponCodesSuppliedAndOneMatches_ReturnsEligible()
    {
        var discount = CreateDiscount(code: "SAVE10");

        var result = DiscountEligibility.Evaluate(discount, new DiscountUsage(0, 0), ["RANDOM", "SAVE10", "WELCOME"], DefaultAsOf);

        result.Should().BeNull();
    }

    [Fact]
    public void Evaluate_WhenCodeIsNull_IgnoresCouponCodesAndIsEligible()
    {
        var discount = CreateDiscount(code: null);

        var result = DiscountEligibility.Evaluate(discount, new DiscountUsage(0, 0), [], DefaultAsOf);

        result.Should().BeNull();
    }

    [Fact]
    public void Evaluate_StartsAtBoundaries_ExactStartIsEligible_OneTickBeforeIsNotStarted()
    {
        var startsAt = DefaultAsOf;
        var discount = CreateDiscount(startsAt: startsAt);

        var exactResult = DiscountEligibility.Evaluate(discount, new DiscountUsage(0, 0), [], startsAt);
        var beforeResult = DiscountEligibility.Evaluate(discount, new DiscountUsage(0, 0), [], startsAt.AddTicks(-1));

        exactResult.Should().BeNull();
        beforeResult.Should().Be(DiscountRejectionReason.NotStarted);
    }

    [Fact]
    public void Evaluate_EndsAtBoundaries_ExactEndIsExpired_OneTickAfterIsExpired()
    {
        var endsAt = DefaultAsOf;
        var discount = CreateDiscount(endsAt: endsAt);

        var exactResult = DiscountEligibility.Evaluate(discount, new DiscountUsage(0, 0), [], endsAt);
        var afterResult = DiscountEligibility.Evaluate(discount, new DiscountUsage(0, 0), [], endsAt.AddTicks(1));

        exactResult.Should().Be(DiscountRejectionReason.Expired);
        afterResult.Should().Be(DiscountRejectionReason.Expired);
    }

    [Fact]
    public void Evaluate_GlobalLimitBoundaries_LimitMinusOneIsEligible_LimitIsRejected()
    {
        var discount = CreateDiscount(globalLimit: 5);

        var eligibleResult = DiscountEligibility.Evaluate(discount, new DiscountUsage(GlobalUsed: 4, UserUsed: 0), [], DefaultAsOf);
        var rejectedResult = DiscountEligibility.Evaluate(discount, new DiscountUsage(GlobalUsed: 5, UserUsed: 0), [], DefaultAsOf);
        var overResult = DiscountEligibility.Evaluate(discount, new DiscountUsage(GlobalUsed: 6, UserUsed: 0), [], DefaultAsOf);

        eligibleResult.Should().BeNull();
        rejectedResult.Should().Be(DiscountRejectionReason.GlobalLimitReached);
        overResult.Should().Be(DiscountRejectionReason.GlobalLimitReached);
    }

    [Fact]
    public void Evaluate_PerUserLimitBoundaries_LimitMinusOneIsEligible_LimitIsRejected()
    {
        var discount = CreateDiscount(perUserLimit: 2);

        var eligibleResult = DiscountEligibility.Evaluate(discount, new DiscountUsage(GlobalUsed: 0, UserUsed: 1), [], DefaultAsOf);
        var rejectedResult = DiscountEligibility.Evaluate(discount, new DiscountUsage(GlobalUsed: 0, UserUsed: 2), [], DefaultAsOf);
        var overResult = DiscountEligibility.Evaluate(discount, new DiscountUsage(GlobalUsed: 0, UserUsed: 3), [], DefaultAsOf);

        eligibleResult.Should().BeNull();
        rejectedResult.Should().Be(DiscountRejectionReason.UserLimitReached);
        overResult.Should().Be(DiscountRejectionReason.UserLimitReached);
    }

    [Fact]
    public void Evaluate_NullLimits_TreatedAsUnlimitedAndEligible()
    {
        var discount = CreateDiscount(globalLimit: null, perUserLimit: null);

        var result = DiscountEligibility.Evaluate(discount, new DiscountUsage(GlobalUsed: 99999, UserUsed: 999), [], DefaultAsOf);

        result.Should().BeNull();
    }

    [Fact]
    public void Evaluate_PrecedenceOrder_InactiveWinsOverCouponMismatchAndExpired()
    {
        var discount = CreateDiscount(
            isActive: false,
            code: "CODE",
            startsAt: DefaultAsOf.AddDays(-10),
            endsAt: DefaultAsOf.AddDays(-5));

        var result = DiscountEligibility.Evaluate(discount, new DiscountUsage(0, 0), ["WRONG"], DefaultAsOf);

        result.Should().Be(DiscountRejectionReason.Inactive);
    }

    [Fact]
    public void Evaluate_PrecedenceOrder_CouponRequiredWinsOverDatesAndLimits()
    {
        var discount = CreateDiscount(
            isActive: true,
            code: "CODE",
            startsAt: DefaultAsOf.AddDays(5),
            globalLimit: 1);

        var result = DiscountEligibility.Evaluate(discount, new DiscountUsage(GlobalUsed: 10, UserUsed: 0), [], DefaultAsOf);

        result.Should().Be(DiscountRejectionReason.CouponRequired);
    }

    [Fact]
    public void Evaluate_PrecedenceOrder_NotStartedWinsOverGlobalLimitReached()
    {
        var discount = CreateDiscount(
            isActive: true,
            startsAt: DefaultAsOf.AddDays(1),
            globalLimit: 5);

        var result = DiscountEligibility.Evaluate(discount, new DiscountUsage(GlobalUsed: 10, UserUsed: 0), [], DefaultAsOf);

        result.Should().Be(DiscountRejectionReason.NotStarted);
    }

    [Fact]
    public void Evaluate_PrecedenceOrder_GlobalLimitWinsOverUserLimit()
    {
        var discount = CreateDiscount(
            isActive: true,
            globalLimit: 5,
            perUserLimit: 2);

        var result = DiscountEligibility.Evaluate(discount, new DiscountUsage(GlobalUsed: 5, UserUsed: 2), [], DefaultAsOf);

        result.Should().Be(DiscountRejectionReason.GlobalLimitReached);
    }

    [Fact]
    public void Evaluate_NullCouponCodesOrUsageOrNullItem_HandlesGracefully()
    {
        var d = CreateDiscount(code: "SAVE");
        var res1 = DiscountEligibility.Evaluate(d, null!, null!, DefaultAsOf);
        res1.Should().Be(DiscountRejectionReason.CouponRequired);

        var res2 = DiscountEligibility.Evaluate(d, null!, [null!, "OTHER"], DefaultAsOf);
        res2.Should().Be(DiscountRejectionReason.CodeMismatch);

        var dNoCode = CreateDiscount(code: null, globalLimit: 5);
        var res3 = DiscountEligibility.Evaluate(dNoCode, null!, [], DefaultAsOf);
        res3.Should().BeNull();
    }
}

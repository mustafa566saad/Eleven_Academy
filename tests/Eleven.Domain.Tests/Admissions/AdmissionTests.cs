using Eleven.Domain.Admissions;
using Eleven.Domain.Entities;
using Eleven.Domain.Pricing;
using FluentAssertions;
using Status = Eleven.Domain.Admissions.EnrollmentRequestStatus;

namespace Eleven.Domain.Tests.Admissions;

public class AdmissionTests
{
    [Theory]
    [InlineData(1000, 800)]
    [InlineData(2000, 1700)]
    [InlineData(1000.03, 800.02)]
    public void Capped_percentage_is_applied_once_across_package_lines(decimal price, decimal expected)
    {
        var now = DateTimeOffset.UnixEpoch;
        var ids = new[] { Guid.NewGuid(), Guid.NewGuid() };
        var discount = new DiscountInput(Guid.NewGuid(), "ELEVEN20", DiscountType.Percentage, 20,
            StackingPolicy.Exclusive, true, now, now.AddDays(1), 100, 1, 300, ids);
        var input = new PricingInput(price, new(PricingPlanType.Monthly, 3), [discount],
            new Dictionary<Guid, DiscountUsage>(), [" eleven20 "], now, ids);
        var b = PricingCalculationService.Calculate(input);
        b.Total.Should().Be(expected);
        b.Installments.Sum().Should().Be(expected);
        b.Applied.Single().Allocations!.Values.Sum().Should().Be(price - expected);
        PricingCalculationService.Calculate(input with { AsOf = now.AddDays(1) }).Total.Should().Be(price);
        var scoped = discount with { EligibleLines = [ids[0]], Type = DiscountType.FixedAmount, Value = 9999, MaxDiscountAmount = null };
        PricingCalculationService.Calculate(input with { Discounts = [scoped] }).Total.Should().Be(price - Math.Floor(price * 50) / 100);
    }

    [Theory]
    [InlineData(Status.Expired)]
    [InlineData(Status.Cancelled)]
    public void Terminal_release_records_cash_liability_and_releases_every_hold(Status end)
    {
        var r = new EnrollmentRequest { Seats = [new(), new()], Receipts = [new() { Amount = 50 }],
            Uses = [new() { Status = RedemptionStatus.Reserved }] };
        var now = DateTimeOffset.UnixEpoch;
        r.Move(Status.Enrolled, now, null).Should().BeFalse();
        r.Move(Status.Rejected, now, null, " ").Should().BeFalse();
        r.Move(Status.Waitlisted, now, null).Should().BeTrue();
        r.Move(Status.Approved, now, null).Should().BeTrue();
        r.Move(Status.Rejected, now, null, "reason").Should().BeFalse();
        r.Move(end, now, null).Should().BeTrue();
        r.Seats.Should().OnlyContain(x => !x.Open);
        r.Receipts.Single().ReturnDue.Should().BeTrue();
        r.Uses.Single().Status.Should().Be(RedemptionStatus.Released);
        Enum.GetValues<Status>().Should().OnlyContain(s => !r.CanMove(s));
    }
}

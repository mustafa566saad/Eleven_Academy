using System.Text.Json;
using Eleven.Domain.Pricing;
using FluentAssertions;
using Xunit;

namespace Eleven.Domain.Tests.Pricing;

public class SnapshotPriceDataTests
{
    [Fact]
    public void SnapshotPriceData_JsonRoundTrip_PreservesAllFieldsAndSchemaVersion()
    {
        var calculatedAt = new DateTimeOffset(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);
        var original = new SnapshotPriceData(
            planType: PricingPlanType.Monthly,
            subtotal: 1500.00m,
            appliedDiscounts:
            [
                new AppliedDiscount(Guid.NewGuid(), "PROMO2026", DiscountType.FixedAmount, 200m, 200m),
                new AppliedDiscount(Guid.NewGuid(), null, DiscountType.Percentage, 10m, 130m)
            ],
            total: 1170.00m,
            installments: [390.00m, 390.00m, 390.00m],
            currency: "EGP",
            calculatedAt: calculatedAt);

        var json = JsonSerializer.Serialize(original);
        var deserialized = JsonSerializer.Deserialize<SnapshotPriceData>(json);

        deserialized.Should().NotBeNull();
        deserialized!.SchemaVersion.Should().Be(1);
        deserialized.PlanType.Should().Be(PricingPlanType.Monthly);
        deserialized.Subtotal.Should().Be(1500.00m);
        deserialized.Total.Should().Be(1170.00m);
        deserialized.Currency.Should().Be("EGP");
        deserialized.CalculatedAt.Should().Be(calculatedAt);
        deserialized.Installments.Should().Equal(390.00m, 390.00m, 390.00m);
        deserialized.AppliedDiscounts.Should().HaveCount(2);
        deserialized.AppliedDiscounts[0].Code.Should().Be("PROMO2026");
        deserialized.AppliedDiscounts[0].AmountOff.Should().Be(200m);
        deserialized.AppliedDiscounts[1].Code.Should().BeNull();
        deserialized.AppliedDiscounts[1].AmountOff.Should().Be(130m);
        deserialized.Applied.Should().BeEquivalentTo(deserialized.AppliedDiscounts);
    }
}

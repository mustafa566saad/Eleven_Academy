using Eleven.Domain.Enrollments;
using FluentAssertions;
using Xunit;

namespace Eleven.Domain.Tests.Enrollments;

public class PaymentAllocatorTests
{
    [Fact]
    public void Allocate_150AgainstThree100Installments_Gives100And50()
    {
        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();
        var id3 = Guid.NewGuid();

        var installments = new[]
        {
            new InstallmentState(id1, 1, new DateOnly(2024, 1, 1), 100m, 0m, InstallmentStatus.Pending),
            new InstallmentState(id2, 2, new DateOnly(2024, 2, 1), 100m, 0m, InstallmentStatus.Pending),
            new InstallmentState(id3, 3, new DateOnly(2024, 3, 1), 100m, 0m, InstallmentStatus.Pending)
        };

        var result = PaymentAllocator.Allocate(150m, installments, null);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().HaveCount(2);
        result.Value[0].Should().Be(new AllocationLine(id1, 100m));
        result.Value[1].Should().Be(new AllocationLine(id2, 50m));
    }

    [Fact]
    public void Allocate_ExactPayment_AllocatesExactAmountAcrossAllInstallments()
    {
        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();

        var installments = new[]
        {
            new InstallmentState(id1, 1, new DateOnly(2024, 1, 1), 100m, 0m, InstallmentStatus.Pending),
            new InstallmentState(id2, 2, new DateOnly(2024, 2, 1), 100m, 0m, InstallmentStatus.Pending)
        };

        var result = PaymentAllocator.Allocate(200m, installments, null);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().HaveCount(2);
        result.Value[0].Should().Be(new AllocationLine(id1, 100m));
        result.Value[1].Should().Be(new AllocationLine(id2, 100m));
    }

    [Fact]
    public void Allocate_TargetInstallment_PartialExactAndOver()
    {
        var targetId = Guid.NewGuid();
        var otherId = Guid.NewGuid();

        var installments = new[]
        {
            new InstallmentState(targetId, 1, new DateOnly(2024, 1, 1), 100m, 20m, InstallmentStatus.Pending),
            new InstallmentState(otherId, 2, new DateOnly(2024, 2, 1), 100m, 0m, InstallmentStatus.Pending)
        };

        // Partial payment to target (remaining is 80, paying 50)
        var partialRes = PaymentAllocator.Allocate(50m, installments, targetId);
        partialRes.IsSuccess.Should().BeTrue();
        partialRes.Value.Should().ContainSingle();
        partialRes.Value[0].Should().Be(new AllocationLine(targetId, 50m));

        // Exact payment to target (paying remaining 80)
        var exactRes = PaymentAllocator.Allocate(80m, installments, targetId);
        exactRes.IsSuccess.Should().BeTrue();
        exactRes.Value.Should().ContainSingle();
        exactRes.Value[0].Should().Be(new AllocationLine(targetId, 80m));

        // Overpayment to target (paying 80.01)
        var overRes = PaymentAllocator.Allocate(80.01m, installments, targetId);
        overRes.IsFailure.Should().BeTrue();
        overRes.Error.Code.Should().Be("Payment.ExceedsInstallment");

        // Target not found
        var notFoundRes = PaymentAllocator.Allocate(50m, installments, Guid.NewGuid());
        notFoundRes.IsFailure.Should().BeTrue();
        notFoundRes.Error.Code.Should().Be("Payment.TargetNotFound");

        // Target Paid is not payable
        var paidInstallments = new[]
        {
            new InstallmentState(targetId, 1, new DateOnly(2024, 1, 1), 100m, 100m, InstallmentStatus.Paid)
        };
        var targetPaidRes = PaymentAllocator.Allocate(50m, paidInstallments, targetId);
        targetPaidRes.IsFailure.Should().BeTrue();
        targetPaidRes.Error.Code.Should().Be("Payment.TargetNotPayable");

        // Target Waived is not payable
        var waivedInstallments = new[]
        {
            new InstallmentState(targetId, 1, new DateOnly(2024, 1, 1), 100m, 0m, InstallmentStatus.Waived)
        };
        var targetWaivedRes = PaymentAllocator.Allocate(50m, waivedInstallments, targetId);
        targetWaivedRes.IsFailure.Should().BeTrue();
        targetWaivedRes.Error.Code.Should().Be("Payment.TargetNotPayable");
    }

    [Fact]
    public void Allocate_PaidAndWaivedInstallments_AreSkippedInFifo()
    {
        var paidId = Guid.NewGuid();
        var waivedId = Guid.NewGuid();
        var pendingId1 = Guid.NewGuid();
        var pendingId2 = Guid.NewGuid();

        var installments = new[]
        {
            new InstallmentState(paidId, 1, new DateOnly(2024, 1, 1), 100m, 100m, InstallmentStatus.Paid),
            new InstallmentState(waivedId, 2, new DateOnly(2024, 2, 1), 100m, 0m, InstallmentStatus.Waived),
            new InstallmentState(pendingId1, 3, new DateOnly(2024, 3, 1), 100m, 0m, InstallmentStatus.Pending),
            new InstallmentState(pendingId2, 4, new DateOnly(2024, 4, 1), 100m, 0m, InstallmentStatus.Pending)
        };

        var result = PaymentAllocator.Allocate(150m, installments, null);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().HaveCount(2);
        result.Value[0].Should().Be(new AllocationLine(pendingId1, 100m));
        result.Value[1].Should().Be(new AllocationLine(pendingId2, 50m));
    }

    [Fact]
    public void Allocate_NothingPayable_ReturnsNothingToPayError()
    {
        var installments = new[]
        {
            new InstallmentState(Guid.NewGuid(), 1, new DateOnly(2024, 1, 1), 100m, 100m, InstallmentStatus.Paid),
            new InstallmentState(Guid.NewGuid(), 2, new DateOnly(2024, 2, 1), 100m, 0m, InstallmentStatus.Waived)
        };

        var result = PaymentAllocator.Allocate(50m, installments, null);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Payment.NothingToPay");
    }

    [Fact]
    public void Allocate_Overpay_ReturnsExceedsOutstandingError()
    {
        var installments = new[]
        {
            new InstallmentState(Guid.NewGuid(), 1, new DateOnly(2024, 1, 1), 100m, 0m, InstallmentStatus.Pending),
            new InstallmentState(Guid.NewGuid(), 2, new DateOnly(2024, 2, 1), 100m, 0m, InstallmentStatus.Pending)
        };

        var result = PaymentAllocator.Allocate(200.01m, installments, null);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Payment.ExceedsOutstanding");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-0.01)]
    [InlineData(10.123)]
    [InlineData(0.001)]
    public void Allocate_InvalidAmounts_ReturnsAmountInvalidError(decimal invalidAmount)
    {
        var installments = new[]
        {
            new InstallmentState(Guid.NewGuid(), 1, new DateOnly(2024, 1, 1), 100m, 0m, InstallmentStatus.Pending)
        };

        var result = PaymentAllocator.Allocate(invalidAmount, installments, null);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Payment.AmountInvalid");
    }

    [Fact]
    public void Apply_ThenReverse_RestoresOriginalState()
    {
        // 1. Partial payment on pending installment
        var originalPartial = new InstallmentState(Guid.NewGuid(), 1, new DateOnly(2024, 1, 1), 100m, 20m, InstallmentStatus.Pending);
        var appliedPartial = PaymentAllocator.Apply(originalPartial, 30m);
        appliedPartial.PaidAmount.Should().Be(50m);
        appliedPartial.Status.Should().Be(InstallmentStatus.Pending);

        var reversedPartial = PaymentAllocator.Reverse(appliedPartial, 30m);
        reversedPartial.Should().Be(originalPartial);

        // 2. Full payment turning installment into Paid, then reversal back to Pending
        var originalFull = new InstallmentState(Guid.NewGuid(), 2, new DateOnly(2024, 2, 1), 100m, 0m, InstallmentStatus.Pending);
        var appliedFull = PaymentAllocator.Apply(originalFull, 100m);
        appliedFull.PaidAmount.Should().Be(100m);
        appliedFull.Status.Should().Be(InstallmentStatus.Paid);

        var reversedFull = PaymentAllocator.Reverse(appliedFull, 100m);
        reversedFull.Should().Be(originalFull);

        // 3. Waived installment stays Waived
        var originalWaived = new InstallmentState(Guid.NewGuid(), 3, new DateOnly(2024, 3, 1), 100m, 10m, InstallmentStatus.Waived);
        var appliedWaived = PaymentAllocator.Apply(originalWaived, 40m);
        appliedWaived.PaidAmount.Should().Be(50m);
        appliedWaived.Status.Should().Be(InstallmentStatus.Waived);

        var reversedWaived = PaymentAllocator.Reverse(appliedWaived, 40m);
        reversedWaived.Should().Be(originalWaived);
    }

    [Fact]
    public void Allocate_UnorderedInputList_IsStillFifoByDueDateThenSequence()
    {
        var idC = Guid.NewGuid();
        var idA = Guid.NewGuid();
        var idB2 = Guid.NewGuid();
        var idB1 = Guid.NewGuid();

        var installments = new[]
        {
            new InstallmentState(idC, 3, new DateOnly(2024, 3, 1), 100m, 0m, InstallmentStatus.Pending),
            new InstallmentState(idA, 1, new DateOnly(2024, 1, 1), 100m, 0m, InstallmentStatus.Pending),
            new InstallmentState(idB2, 2, new DateOnly(2024, 2, 1), 100m, 0m, InstallmentStatus.Pending),
            new InstallmentState(idB1, 1, new DateOnly(2024, 2, 1), 100m, 0m, InstallmentStatus.Pending)
        };

        var result = PaymentAllocator.Allocate(250m, installments, null);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().HaveCount(3);
        result.Value[0].Should().Be(new AllocationLine(idA, 100m));
        result.Value[1].Should().Be(new AllocationLine(idB1, 100m));
        result.Value[2].Should().Be(new AllocationLine(idB2, 50m));
    }
}

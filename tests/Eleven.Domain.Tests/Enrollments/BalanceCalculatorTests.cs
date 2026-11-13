using Eleven.Domain.Enrollments;
using FluentAssertions;
using Xunit;

namespace Eleven.Domain.Tests.Enrollments;

public class BalanceCalculatorTests
{
    private readonly DateOnly _today = new(2024, 6, 15);

    [Fact]
    public void Calculate_EmptyOrNullList_ReturnsAllZeros()
    {
        var emptyRes = BalanceCalculator.Calculate(Array.Empty<InstallmentState>(), _today);
        emptyRes.TotalAmount.Should().Be(0m);
        emptyRes.PaidAmount.Should().Be(0m);
        emptyRes.Outstanding.Should().Be(0m);
        emptyRes.OverdueAmount.Should().Be(0m);
        emptyRes.OverdueCount.Should().Be(0);

        var nullRes = BalanceCalculator.Calculate(null!, _today);
        nullRes.TotalAmount.Should().Be(0m);
        nullRes.PaidAmount.Should().Be(0m);
        nullRes.Outstanding.Should().Be(0m);
        nullRes.OverdueAmount.Should().Be(0m);
        nullRes.OverdueCount.Should().Be(0);
    }

    [Fact]
    public void Calculate_MixedList_ComputesAccurateTotalsAndOverdueMetrics()
    {
        var pastDate = _today.AddDays(-10);
        var futureDate = _today.AddDays(10);

        var installments = new[]
        {
            // 1. Fully paid installment (past due date): Amount 100, Paid 100 -> not overdue, not outstanding
            new InstallmentState(Guid.NewGuid(), 1, pastDate, 100m, 100m, InstallmentStatus.Paid),

            // 2. Partially paid installment (past due date): Amount 100, Paid 40 -> Overdue, outstanding 60, overdue 60
            new InstallmentState(Guid.NewGuid(), 2, pastDate, 100m, 40m, InstallmentStatus.Pending),

            // 3. Unpaid installment (future due date): Amount 150, Paid 0 -> Pending, outstanding 150, not overdue
            new InstallmentState(Guid.NewGuid(), 3, futureDate, 150m, 0m, InstallmentStatus.Pending),

            // 4. Waived installment: Amount 200, Paid 25 -> Excluded from TotalAmount and Outstanding; Paid 25 included in PaidAmount
            new InstallmentState(Guid.NewGuid(), 4, pastDate, 200m, 25m, InstallmentStatus.Waived)
        };

        var balance = BalanceCalculator.Calculate(installments, _today);

        // TotalAmount excludes waived: 100 + 100 + 150 = 350
        balance.TotalAmount.Should().Be(350m);

        // PaidAmount sums everything paid across all installments: 100 + 40 + 0 + 25 = 165
        balance.PaidAmount.Should().Be(165m);

        // Outstanding excludes waived: (100 - 100) + (100 - 40) + (150 - 0) = 0 + 60 + 150 = 210
        balance.Outstanding.Should().Be(210m);

        // Overdue is effective overdue non-waived remaining: inst 2 remaining is 60
        balance.OverdueAmount.Should().Be(60m);
        balance.OverdueCount.Should().Be(1);
    }
}

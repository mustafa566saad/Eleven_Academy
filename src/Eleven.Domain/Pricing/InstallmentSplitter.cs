namespace Eleven.Domain.Pricing;

public static class InstallmentSplitter
{
    public static IReadOnlyList<decimal> Split(decimal total, int count)
    {
        if (count < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(count), "Count must be at least 1.");
        }

        if (total < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(total), "Total cannot be negative.");
        }

        decimal roundedTotal = MoneyMath.Round2(total);
        if (count == 1)
        {
            return [roundedTotal];
        }

        decimal baseAmount = Math.Floor((roundedTotal / count) * 100m) / 100m;
        var installments = new decimal[count];
        decimal allocated = 0m;

        for (int i = 0; i < count - 1; i++)
        {
            installments[i] = baseAmount;
            allocated += baseAmount;
        }

        installments[count - 1] = MoneyMath.Round2(roundedTotal - allocated);
        return installments;
    }
}

using Eleven.Domain.Pricing;

namespace Eleven.Domain.Reports;

public static class CohortFillRateCalculator
{
    public static decimal? CalculatePercentage(int enrolledCount, int? capacity)
    {
        if (capacity is null || capacity <= 0)
        {
            return null;
        }

        return MoneyMath.Round2(((decimal)enrolledCount / capacity.Value) * 100m);
    }

    public static CohortFillRateResult Summarize(int enrolledCount, int? capacity) =>
        new(enrolledCount, capacity, CalculatePercentage(enrolledCount, capacity));
}

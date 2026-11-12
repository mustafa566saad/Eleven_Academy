namespace Eleven.Domain.Pricing;

public static class MoneyMath
{
    public static decimal Round2(decimal value) =>
        Math.Round(value, 2, MidpointRounding.AwayFromZero);
}

namespace Eleven.Domain.Pricing;

public enum PricingPlanType
{
    Full = 1,
    Monthly = 2
}

public enum DiscountType
{
    Percentage = 1,
    FixedAmount = 2
}

public enum StackingPolicy
{
    Exclusive = 1,
    Stackable = 2
}

public enum DiscountRejectionReason
{
    Inactive = 1,
    CouponRequired = 2,
    CodeMismatch = 3,
    NotStarted = 4,
    Expired = 5,
    GlobalLimitReached = 6,
    UserLimitReached = 7,
    NotStackable = 8
}

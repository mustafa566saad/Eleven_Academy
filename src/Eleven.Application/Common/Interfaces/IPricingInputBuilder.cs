using Eleven.Domain.Entities;
using Eleven.Domain.Pricing;

namespace Eleven.Application.Common.Interfaces;

/// <summary>
/// Builds a domain PricingInput instance for a given plan and student context,
/// querying candidate discounts and computing usage counters.
/// </summary>
public interface IPricingInputBuilder
{
    Task<PricingInput> BuildAsync(
        PricingPlan plan,
        Guid studentId,
        IReadOnlyList<string>? couponCodes,
        DateTimeOffset asOf,
        CancellationToken cancellationToken = default);
}


using Eleven.Application.Pricing.Preview.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Pricing;

namespace Eleven.Application.Common.Interfaces;

public interface IPricingPreviewService
{
    Task<Result<PriceBreakdown>> CalculateAsync(
        CalculatePriceRequest request,
        CancellationToken cancellationToken = default);
}

using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Domain.Pricing;
using Eleven.Application.Pricing.Preview.DTOs;

namespace Eleven.Application.Common.Interfaces;

public interface IPricingInputBuilder
{
    Task<Result<PriceBreakdown>> CalculateAsync(PricingPlan plan, Guid studentId, IReadOnlyList<string>? couponCodes,
        DateTimeOffset asOf, CancellationToken ct, Guid? cohortId = null, Guid? packageId = null,
        Guid[]? additionalCohortIds = null, CalculatePriceRequest? simulation = null);
}

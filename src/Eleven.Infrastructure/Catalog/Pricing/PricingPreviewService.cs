using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Domain.Enrollments;
using Microsoft.Extensions.Options;
using System.Security.Cryptography;
using System.Text.Json;
using Eleven.Application.Pricing.Preview.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Pricing;

public class PricingPreviewService(ElevenDbContext db, IDateTimeProvider clock, IPricingInputBuilder pricing, IOptions<AcademyOptions> options) : IPricingPreviewService
{
    public async Task<Result<PriceBreakdown>> CalculateAsync(CalculatePriceRequest request, CancellationToken cancellationToken = default)
    {
        var plan = await db.PricingPlans.AsNoTracking().SingleOrDefaultAsync(p => p.Id == request.PlanId, cancellationToken);
        if (plan == null) return Error.NotFound("PricingPlan.NotFound", "");
        var result = await pricing.CalculateAsync(plan, request.StudentId ?? request.UserId ?? Guid.Empty,
            request.CouponCodes, request.AsOf ?? clock.UtcNowOffset, cancellationToken, request.CohortId,
            request.PackageId, request.AdditionalCohortIds, request);
        if (result.IsFailure) return result.Error;
        var today = AcademyDate.Today(request.AsOf ?? clock.UtcNowOffset, options.Value.GetTimeZoneInfo());
        var b = result.Value;
        var schedule = InstallmentScheduleGenerator.Generate(b.Installments.Where(x => x > 0).ToArray(), today);
        return b with
        {
            OriginalAmount = request.PackageId.HasValue ? b.Subtotal : plan.Price,
            Schedule = schedule,
            QuoteReference = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { request, b, schedule })))
        };
    }
}

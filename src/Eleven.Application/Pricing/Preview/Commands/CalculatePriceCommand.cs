using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Pricing.Preview.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Pricing;
using FluentValidation;

namespace Eleven.Application.Pricing.Preview.Commands;

public record CalculatePriceCommand(CalculatePriceRequest Request) : ICommand<PriceBreakdown>;

public class CalculatePriceCommandValidator : AbstractValidator<CalculatePriceCommand>
{
    public CalculatePriceCommandValidator()
    {
        RuleFor(x => x.Request)
            .NotNull().WithMessage("Request is required.");

        RuleFor(x => x.Request.PlanId)
            .NotEmpty().WithMessage("Plan ID is required.");
    }
}

public class CalculatePriceCommandHandler(IPricingPreviewService pricingPreviewService)
    : ICommandHandler<CalculatePriceCommand, PriceBreakdown>
{
    public Task<Result<PriceBreakdown>> HandleAsync(
        CalculatePriceCommand command,
        CancellationToken cancellationToken = default)
    {
        return pricingPreviewService.CalculateAsync(command.Request, cancellationToken);
    }
}

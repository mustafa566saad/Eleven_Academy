using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Pricing.Plans.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Pricing;
using FluentValidation;

namespace Eleven.Application.Pricing.Plans.Commands;

public record CreatePricingPlanCommand(
    Guid CourseId,
    string Name,
    PricingPlanType Type,
    decimal Price,
    decimal? DiscountedPrice,
    int InstallmentsCount,
    decimal? InstallmentAmount,
    int? DueDayOfMonth,
    bool IsActive,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt) : ICommand<AdminPricingPlanDto>;

public class CreatePricingPlanCommandValidator : AbstractValidator<CreatePricingPlanCommand>
{
    public CreatePricingPlanCommandValidator()
    {
        RuleFor(x => x.CourseId)
            .NotEmpty().WithMessage("Course ID is required.");

        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Plan name is required.")
            .MaximumLength(200).WithMessage("Name cannot exceed 200 characters.");

        RuleFor(x => x.Price)
            .GreaterThanOrEqualTo(0).WithMessage("Price cannot be negative.");

        RuleFor(x => x.DiscountedPrice)
            .GreaterThanOrEqualTo(0)
            .When(x => x.DiscountedPrice.HasValue)
            .WithMessage("Discounted price cannot be negative.");

        RuleFor(x => x.InstallmentsCount)
            .Equal(1)
            .When(x => x.Type == PricingPlanType.Full)
            .WithMessage("Full plan must have exactly 1 installment.");

        RuleFor(x => x.InstallmentsCount)
            .InclusiveBetween(2, 36)
            .When(x => x.Type == PricingPlanType.Monthly)
            .WithMessage("Monthly plan installments count must be between 2 and 36.");

        RuleFor(x => x.DueDayOfMonth)
            .InclusiveBetween(1, 28)
            .When(x => x.DueDayOfMonth.HasValue)
            .WithMessage("Due day of month must be between 1 and 28.");
    }
}

public class CreatePricingPlanCommandHandler(IPricingPlanService pricingPlanService)
    : ICommandHandler<CreatePricingPlanCommand, AdminPricingPlanDto>
{
    public Task<Result<AdminPricingPlanDto>> HandleAsync(CreatePricingPlanCommand command, CancellationToken cancellationToken = default)
    {
        return pricingPlanService.CreateAsync(
            command.CourseId,
            command.Name,
            command.Type,
            command.Price,
            command.DiscountedPrice,
            command.InstallmentsCount,
            command.InstallmentAmount,
            command.DueDayOfMonth,
            command.IsActive,
            command.StartsAt,
            command.EndsAt,
            cancellationToken);
    }
}

public record UpdatePricingPlanCommand(
    Guid Id,
    Guid CourseId,
    string Name,
    PricingPlanType Type,
    decimal Price,
    decimal? DiscountedPrice,
    int InstallmentsCount,
    decimal? InstallmentAmount,
    int? DueDayOfMonth,
    bool IsActive,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt) : ICommand<AdminPricingPlanDto>;

public class UpdatePricingPlanCommandValidator : AbstractValidator<UpdatePricingPlanCommand>
{
    public UpdatePricingPlanCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Plan ID is required.");

        RuleFor(x => x.CourseId)
            .NotEmpty().WithMessage("Course ID is required.");

        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Plan name is required.")
            .MaximumLength(200).WithMessage("Name cannot exceed 200 characters.");

        RuleFor(x => x.Price)
            .GreaterThanOrEqualTo(0).WithMessage("Price cannot be negative.");

        RuleFor(x => x.DiscountedPrice)
            .GreaterThanOrEqualTo(0)
            .When(x => x.DiscountedPrice.HasValue)
            .WithMessage("Discounted price cannot be negative.");

        RuleFor(x => x.InstallmentsCount)
            .Equal(1)
            .When(x => x.Type == PricingPlanType.Full)
            .WithMessage("Full plan must have exactly 1 installment.");

        RuleFor(x => x.InstallmentsCount)
            .InclusiveBetween(2, 36)
            .When(x => x.Type == PricingPlanType.Monthly)
            .WithMessage("Monthly plan installments count must be between 2 and 36.");

        RuleFor(x => x.DueDayOfMonth)
            .InclusiveBetween(1, 28)
            .When(x => x.DueDayOfMonth.HasValue)
            .WithMessage("Due day of month must be between 1 and 28.");
    }
}

public class UpdatePricingPlanCommandHandler(IPricingPlanService pricingPlanService)
    : ICommandHandler<UpdatePricingPlanCommand, AdminPricingPlanDto>
{
    public Task<Result<AdminPricingPlanDto>> HandleAsync(UpdatePricingPlanCommand command, CancellationToken cancellationToken = default)
    {
        return pricingPlanService.UpdateAsync(
            command.Id,
            command.CourseId,
            command.Name,
            command.Type,
            command.Price,
            command.DiscountedPrice,
            command.InstallmentsCount,
            command.InstallmentAmount,
            command.DueDayOfMonth,
            command.IsActive,
            command.StartsAt,
            command.EndsAt,
            cancellationToken);
    }
}

public record DeletePricingPlanCommand(Guid Id) : ICommand<bool>;

public class DeletePricingPlanCommandValidator : AbstractValidator<DeletePricingPlanCommand>
{
    public DeletePricingPlanCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Plan ID is required.");
    }
}

public class DeletePricingPlanCommandHandler(IPricingPlanService pricingPlanService)
    : ICommandHandler<DeletePricingPlanCommand, bool>
{
    public async Task<Result<bool>> HandleAsync(DeletePricingPlanCommand command, CancellationToken cancellationToken = default)
    {
        var result = await pricingPlanService.DeleteAsync(command.Id, cancellationToken);
        if (!result.IsSuccess)
        {
            return Result<bool>.Failure(result.Error);
        }

        return Result<bool>.Success(true);
    }
}

using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Pricing.Discounts.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using FluentValidation;

namespace Eleven.Application.Pricing.Discounts.Commands;

public record CreateDiscountCommand(
    string? Code,
    string Name,
    DiscountType Type,
    decimal Value,
    DiscountScope Scope,
    Guid? ScopeEntityId,
    int? GlobalLimit,
    int? PerUserLimit,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt,
    bool IsActive,
    StackingPolicy Stacking) : ICommand<AdminDiscountDto>;

public class CreateDiscountCommandValidator : AbstractValidator<CreateDiscountCommand>
{
    public CreateDiscountCommandValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Discount name is required.")
            .MaximumLength(200).WithMessage("Discount name cannot exceed 200 characters.");

        RuleFor(x => x.Code)
            .MaximumLength(50).WithMessage("Discount code cannot exceed 50 characters.");

        RuleFor(x => x.Value)
            .GreaterThan(0).WithMessage("Discount value must be greater than 0.");

        RuleFor(x => x.Value)
            .LessThanOrEqualTo(100)
            .When(x => x.Type == DiscountType.Percentage)
            .WithMessage("Percentage discount value cannot exceed 100.");

        RuleFor(x => x.EndsAt)
            .GreaterThan(x => x.StartsAt!.Value)
            .When(x => x.StartsAt.HasValue && x.EndsAt.HasValue)
            .WithMessage("End date must be after start date.");

        RuleFor(x => x.GlobalLimit)
            .GreaterThanOrEqualTo(1)
            .When(x => x.GlobalLimit.HasValue)
            .WithMessage("Global limit must be at least 1.");

        RuleFor(x => x.PerUserLimit)
            .GreaterThanOrEqualTo(1)
            .When(x => x.PerUserLimit.HasValue)
            .WithMessage("Per-user limit must be at least 1.");

        RuleFor(x => x.PerUserLimit)
            .LessThanOrEqualTo(x => x.GlobalLimit!.Value)
            .When(x => x.GlobalLimit.HasValue && x.PerUserLimit.HasValue)
            .WithMessage("Per-user limit cannot exceed global limit.");
    }
}

public class CreateDiscountCommandHandler(IDiscountService discountService)
    : ICommandHandler<CreateDiscountCommand, AdminDiscountDto>
{
    public Task<Result<AdminDiscountDto>> HandleAsync(
        CreateDiscountCommand command,
        CancellationToken cancellationToken = default)
    {
        return discountService.CreateAsync(
            command.Code,
            command.Name,
            command.Type,
            command.Value,
            command.Scope,
            command.ScopeEntityId,
            command.GlobalLimit,
            command.PerUserLimit,
            command.StartsAt,
            command.EndsAt,
            command.IsActive,
            command.Stacking,
            cancellationToken);
    }
}

public record UpdateDiscountCommand(
    Guid Id,
    string? Code,
    string Name,
    DiscountType Type,
    decimal Value,
    DiscountScope Scope,
    Guid? ScopeEntityId,
    int? GlobalLimit,
    int? PerUserLimit,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt,
    bool IsActive,
    StackingPolicy Stacking) : ICommand<AdminDiscountDto>;

public class UpdateDiscountCommandValidator : AbstractValidator<UpdateDiscountCommand>
{
    public UpdateDiscountCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Discount ID is required.");

        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Discount name is required.")
            .MaximumLength(200).WithMessage("Discount name cannot exceed 200 characters.");

        RuleFor(x => x.Code)
            .MaximumLength(50).WithMessage("Discount code cannot exceed 50 characters.");

        RuleFor(x => x.Value)
            .GreaterThan(0).WithMessage("Discount value must be greater than 0.");

        RuleFor(x => x.Value)
            .LessThanOrEqualTo(100)
            .When(x => x.Type == DiscountType.Percentage)
            .WithMessage("Percentage discount value cannot exceed 100.");

        RuleFor(x => x.EndsAt)
            .GreaterThan(x => x.StartsAt!.Value)
            .When(x => x.StartsAt.HasValue && x.EndsAt.HasValue)
            .WithMessage("End date must be after start date.");

        RuleFor(x => x.GlobalLimit)
            .GreaterThanOrEqualTo(1)
            .When(x => x.GlobalLimit.HasValue)
            .WithMessage("Global limit must be at least 1.");

        RuleFor(x => x.PerUserLimit)
            .GreaterThanOrEqualTo(1)
            .When(x => x.PerUserLimit.HasValue)
            .WithMessage("Per-user limit must be at least 1.");

        RuleFor(x => x.PerUserLimit)
            .LessThanOrEqualTo(x => x.GlobalLimit!.Value)
            .When(x => x.GlobalLimit.HasValue && x.PerUserLimit.HasValue)
            .WithMessage("Per-user limit cannot exceed global limit.");
    }
}

public class UpdateDiscountCommandHandler(IDiscountService discountService)
    : ICommandHandler<UpdateDiscountCommand, AdminDiscountDto>
{
    public Task<Result<AdminDiscountDto>> HandleAsync(
        UpdateDiscountCommand command,
        CancellationToken cancellationToken = default)
    {
        return discountService.UpdateAsync(
            command.Id,
            command.Code,
            command.Name,
            command.Type,
            command.Value,
            command.Scope,
            command.ScopeEntityId,
            command.GlobalLimit,
            command.PerUserLimit,
            command.StartsAt,
            command.EndsAt,
            command.IsActive,
            command.Stacking,
            cancellationToken);
    }
}

public record DeleteDiscountCommand(Guid Id) : ICommand<bool>;

public class DeleteDiscountCommandValidator : AbstractValidator<DeleteDiscountCommand>
{
    public DeleteDiscountCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Discount ID is required.");
    }
}

public class DeleteDiscountCommandHandler(
    IEnumerable<IDeletionGuard<Discount>> deletionGuards,
    IDiscountService discountService) : ICommandHandler<DeleteDiscountCommand, bool>
{
    public async Task<Result<bool>> HandleAsync(
        DeleteDiscountCommand command,
        CancellationToken cancellationToken = default)
    {
        foreach (var guard in deletionGuards)
        {
            var guardResult = await guard.CanDeleteAsync(command.Id, cancellationToken);
            if (!guardResult.IsSuccess)
            {
                return Result<bool>.Failure(guardResult.Error);
            }
        }

        var result = await discountService.DeleteAsync(command.Id, cancellationToken);
        if (!result.IsSuccess)
        {
            return Result<bool>.Failure(result.Error);
        }

        return Result.Success(true);
    }
}

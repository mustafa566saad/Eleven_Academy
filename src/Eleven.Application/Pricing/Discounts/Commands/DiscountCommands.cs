using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Pricing.Discounts.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using FluentValidation;

namespace Eleven.Application.Pricing.Discounts.Commands;

public sealed class PromotionValidator : AbstractValidator<CreateDiscountRequest>
{
    public PromotionValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Code).NotEmpty().When(x => x.Code != null);
        RuleFor(x => x.Code).Must(code => code == null || code.Trim().Length <= 50);
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.Scope).IsInEnum();
        RuleFor(x => x.Stacking).IsInEnum();
        RuleFor(x => x.Value).GreaterThan(0).PrecisionScale(18, 2, true);
        RuleFor(x => x.Value).LessThanOrEqualTo(100).When(x => x.Type == DiscountType.Percentage);
        RuleFor(x => x.EndsAt).GreaterThan(x => x.StartsAt!.Value).When(x => x.StartsAt != null);
        RuleFor(x => x.GlobalLimit).GreaterThan(0);
        RuleFor(x => x.PerUserLimit).GreaterThan(0).Must((x, n) => !(n > x.GlobalLimit));
        RuleFor(x => x.PerStudentLimit).GreaterThan(0).Must((x, n) => !(n > x.GlobalLimit)
            && (n == null || x.PerUserLimit == null || n == x.PerUserLimit));
        RuleFor(x => x.MaxDiscountAmount).GreaterThan(0).PrecisionScale(18, 2, true);
        RuleFor(x => x.EligibleStudentIds).NotEmpty().When(x => x.EligibleStudentIds != null);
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

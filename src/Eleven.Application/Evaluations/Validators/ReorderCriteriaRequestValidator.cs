using Eleven.Application.Evaluations.DTOs;
using FluentValidation;

namespace Eleven.Application.Evaluations.Validators;

public sealed class ReorderCriteriaRequestValidator : AbstractValidator<ReorderCriteriaRequest>
{
    public ReorderCriteriaRequestValidator()
    {
        RuleFor(x => x.OrderedIds)
            .NotEmpty().WithMessage("OrderedIds is required.");
    }
}

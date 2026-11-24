using Eleven.Application.Evaluations.DTOs;
using FluentValidation;

namespace Eleven.Application.Evaluations.Validators;

public sealed class UpdateRubricRequestValidator : AbstractValidator<UpdateRubricRequest>
{
    public UpdateRubricRequestValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Rubric name is required.")
            .Must(n => n is null || n.Trim().Length <= 200)
            .WithMessage("Rubric name cannot exceed 200 characters.");

        RuleFor(x => x.Description)
            .MaximumLength(1000)
            .WithMessage("Rubric description cannot exceed 1000 characters.");
    }
}

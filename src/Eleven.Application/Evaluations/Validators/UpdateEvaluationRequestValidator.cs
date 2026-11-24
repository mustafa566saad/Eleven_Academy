using Eleven.Application.Evaluations.DTOs;
using Eleven.Domain.Evaluations;
using FluentValidation;

namespace Eleven.Application.Evaluations.Validators;

public sealed class UpdateEvaluationRequestValidator : AbstractValidator<UpdateEvaluationRequest>
{
    public UpdateEvaluationRequestValidator()
    {
        RuleFor(x => x.RowVersion)
            .NotEmpty().WithMessage("RowVersion is required.")
            .Must(BeValidBase64).WithMessage("RowVersion must be a valid Base64 concurrency token.");

        RuleFor(x => x.Comments)
            .Custom((comments, context) =>
            {
                var result = EvaluationRules.ValidateComments(comments);
                if (!result.IsSuccess)
                {
                    context.AddFailure(result.Error.Description);
                }
            });

        RuleFor(x => x.Scores)
            .NotNull().WithMessage("Scores collection is required.");

        RuleForEach(x => x.Scores).ChildRules(s =>
        {
            s.RuleFor(x => x.CriterionId)
                .NotEmpty().WithMessage("CriterionId is required.");

            s.RuleFor(x => x.Comment)
                .MaximumLength(EvaluationRules.MaxScoreCommentLength)
                .WithMessage($"Score comment cannot exceed {EvaluationRules.MaxScoreCommentLength} characters.");
        });
    }

    private static bool BeValidBase64(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        try
        {
            var bytes = Convert.FromBase64String(value);
            return bytes.Length > 0;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

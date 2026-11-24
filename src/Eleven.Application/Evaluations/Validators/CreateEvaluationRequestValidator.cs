using Eleven.Application.Evaluations.DTOs;
using Eleven.Domain.Evaluations;
using FluentValidation;

namespace Eleven.Application.Evaluations.Validators;

public sealed class CreateEvaluationRequestValidator : AbstractValidator<CreateEvaluationRequest>
{
    public CreateEvaluationRequestValidator()
    {
        RuleFor(x => x.CohortId)
            .NotEmpty().WithMessage("CohortId is required.");

        RuleFor(x => x.StudentId)
            .NotEmpty().WithMessage("StudentId is required.");

        RuleFor(x => x.RubricId)
            .NotEmpty().WithMessage("RubricId is required.");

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
}

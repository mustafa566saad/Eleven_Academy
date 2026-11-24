using Eleven.Application.Evaluations.DTOs;
using FluentValidation;

namespace Eleven.Application.Evaluations.Validators;

public sealed class UpdateCriterionRequestValidator : AbstractValidator<UpdateCriterionRequest>
{
    public UpdateCriterionRequestValidator()
    {
        RuleFor(x => x.MaxScore).ValidCriterionMaxScore();
        RuleFor(x => x.Translations).ValidCriterionTranslations();
        RuleForEach(x => x.Translations).ValidCriterionTranslationItem();
    }
}

using Eleven.Application.Evaluations.DTOs;
using Eleven.Domain.Constants;
using Eleven.Domain.Evaluations;
using FluentValidation;

namespace Eleven.Application.Evaluations.Validators;

internal static class CriterionValidationExtensions
{
    public static IRuleBuilderOptionsConditions<T, decimal> ValidCriterionMaxScore<T>(
        this IRuleBuilder<T, decimal> ruleBuilder)
    {
        return ruleBuilder.Custom((maxScore, context) =>
        {
            var result = EvaluationRules.ValidateCriterionMaxScore(maxScore);
            if (!result.IsSuccess)
            {
                context.AddFailure(result.Error.Description);
            }
        });
    }

    public static IRuleBuilderOptions<T, IReadOnlyList<CriterionTranslationDto>?> ValidCriterionTranslations<T>(
        this IRuleBuilder<T, IReadOnlyList<CriterionTranslationDto>?> ruleBuilder)
    {
        return ruleBuilder
            .NotEmpty().WithMessage("At least one translation is required.")
            .Must(HaveValidArabicTranslation)
            .WithMessage("Arabic translation ('ar') is required with a non-empty name.")
            .Must(HaveUniqueLanguageCodes)
            .WithMessage("Duplicate language codes are not allowed.");
    }

    public static IRuleBuilderOptions<T, CriterionTranslationDto> ValidCriterionTranslationItem<T>(
        this IRuleBuilderInitialCollection<T, CriterionTranslationDto> ruleBuilder)
    {
        return ruleBuilder.ChildRules(t =>
        {
            t.RuleFor(x => x.LanguageCode)
                .NotEmpty().WithMessage("Language code is required.")
                .MaximumLength(10).WithMessage("Language code cannot exceed 10 characters.");

            t.RuleFor(x => x.Name)
                .NotEmpty().WithMessage("Criterion name is required.")
                .Must(n => n is null || n.Trim().Length <= 200)
                .WithMessage("Criterion name cannot exceed 200 characters.");

            t.RuleFor(x => x.Description)
                .MaximumLength(1000)
                .WithMessage("Criterion description cannot exceed 1000 characters.");
        });
    }

    private static bool HaveValidArabicTranslation(IReadOnlyList<CriterionTranslationDto>? translations)
    {
        if (translations is null || translations.Count == 0)
        {
            return false;
        }

        var ar = translations.FirstOrDefault(t =>
            string.Equals(t.LanguageCode?.Trim(), SupportedLanguages.Arabic, StringComparison.OrdinalIgnoreCase));
        return ar is not null && !string.IsNullOrWhiteSpace(ar.Name);
    }

    private static bool HaveUniqueLanguageCodes(IReadOnlyList<CriterionTranslationDto>? translations)
    {
        if (translations is null)
        {
            return true;
        }

        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in translations)
        {
            var code = t.LanguageCode?.Trim() ?? string.Empty;
            if (!set.Add(code))
            {
                return false;
            }
        }

        return true;
    }
}

public sealed class CreateCriterionRequestValidator : AbstractValidator<CreateCriterionRequest>
{
    public CreateCriterionRequestValidator()
    {
        RuleFor(x => x.MaxScore).ValidCriterionMaxScore();
        RuleFor(x => x.Translations).ValidCriterionTranslations();
        RuleForEach(x => x.Translations).ValidCriterionTranslationItem();
    }
}

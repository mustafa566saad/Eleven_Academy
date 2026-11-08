using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Faq.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Faq.Commands;

public record CreateFaqItemCommand(
    int? DisplayOrder,
    bool IsPublished,
    IReadOnlyList<FaqItemTranslationDto> Translations) : ICommand<FaqItemDto>;

public class CreateFaqItemCommandValidator : AbstractValidator<CreateFaqItemCommand>
{
    public CreateFaqItemCommandValidator()
    {
        RuleFor(x => x.Translations)
            .NotEmpty().WithMessage("At least one translation is required.")
            .Must(HaveValidArabicTranslation)
            .WithMessage("Arabic translation ('ar') is required with non-empty question and answer.");

        RuleForEach(x => x.Translations).ChildRules(tr =>
        {
            tr.RuleFor(t => t.Question)
                .MaximumLength(1000).WithMessage("Question cannot exceed 1000 characters.");
            tr.RuleFor(t => t.Answer)
                .MaximumLength(4000).WithMessage("Answer cannot exceed 4000 characters.");
        });
    }

    private static bool HaveValidArabicTranslation(IReadOnlyList<FaqItemTranslationDto>? translations)
    {
        if (translations is null || translations.Count == 0) return false;
        var ar = translations.FirstOrDefault(t => string.Equals(t.LanguageCode, "ar", StringComparison.OrdinalIgnoreCase));
        return ar is not null && !string.IsNullOrWhiteSpace(ar.Question) && !string.IsNullOrWhiteSpace(ar.Answer);
    }
}

public class CreateFaqItemCommandHandler : ICommandHandler<CreateFaqItemCommand, FaqItemDto>
{
    private readonly IFaqService _faqService;

    public CreateFaqItemCommandHandler(IFaqService faqService)
    {
        _faqService = faqService;
    }

    public Task<Result<FaqItemDto>> HandleAsync(CreateFaqItemCommand command, CancellationToken cancellationToken = default)
    {
        return _faqService.CreateAsync(
            command.DisplayOrder,
            command.IsPublished,
            command.Translations,
            cancellationToken);
    }
}

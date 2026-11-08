using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Testimonials.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Testimonials.Commands;

public record UpdateTestimonialCommand(
    Guid Id,
    string AuthorName,
    string? PhotoStorageKey,
    int DisplayOrder,
    bool IsPublished,
    IReadOnlyList<TestimonialTranslationDto> Translations) : ICommand<TestimonialDto>;

public class UpdateTestimonialCommandValidator : AbstractValidator<UpdateTestimonialCommand>
{
    public UpdateTestimonialCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Testimonial ID is required.");

        RuleFor(x => x.AuthorName)
            .NotEmpty().WithMessage("Author name is required.")
            .MaximumLength(200).WithMessage("Author name cannot exceed 200 characters.");

        RuleFor(x => x.PhotoStorageKey)
            .MaximumLength(500).WithMessage("Photo storage key cannot exceed 500 characters.");

        RuleFor(x => x.Translations)
            .NotEmpty().WithMessage("At least one translation is required.")
            .Must(HaveValidArabicTranslation)
            .WithMessage("Arabic translation ('ar') is required with a non-empty content.");
    }

    private static bool HaveValidArabicTranslation(IReadOnlyList<TestimonialTranslationDto>? translations)
    {
        if (translations is null || translations.Count == 0) return false;
        var ar = translations.FirstOrDefault(t => string.Equals(t.LanguageCode, "ar", StringComparison.OrdinalIgnoreCase));
        return ar is not null && !string.IsNullOrWhiteSpace(ar.Content);
    }
}

public class UpdateTestimonialCommandHandler : ICommandHandler<UpdateTestimonialCommand, TestimonialDto>
{
    private readonly ITestimonialService _testimonialService;

    public UpdateTestimonialCommandHandler(ITestimonialService testimonialService)
    {
        _testimonialService = testimonialService;
    }

    public Task<Result<TestimonialDto>> HandleAsync(UpdateTestimonialCommand command, CancellationToken cancellationToken = default)
    {
        return _testimonialService.UpdateAsync(
            command.Id,
            command.AuthorName,
            command.PhotoStorageKey,
            command.DisplayOrder,
            command.IsPublished,
            command.Translations,
            cancellationToken);
    }
}

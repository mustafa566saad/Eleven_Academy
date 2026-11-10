using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Courses.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Courses.Commands;

public record CreateCourseCommand(
    string Slug,
    bool IsPublished,
    int? DisplayOrder,
    IReadOnlyList<CourseTranslationDto> Translations) : ICommand<AdminCourseDto>;

public class CreateCourseCommandValidator : AbstractValidator<CreateCourseCommand>
{
    public CreateCourseCommandValidator()
    {
        RuleFor(x => x.Slug)
            .NotEmpty().WithMessage("Course slug is required.")
            .MaximumLength(200).WithMessage("Slug cannot exceed 200 characters.")
            .Matches("^[a-z0-9]+(?:-[a-z0-9]+)*$").WithMessage("Slug must consist of lowercase alphanumeric characters separated by hyphens.");

        RuleFor(x => x.DisplayOrder)
            .GreaterThanOrEqualTo(0)
            .When(x => x.DisplayOrder.HasValue)
            .WithMessage("Display order cannot be negative.");

        RuleFor(x => x.Translations)
            .NotEmpty().WithMessage("At least one translation is required.")
            .Must(HaveValidArabicTranslation)
            .WithMessage("Arabic translation ('ar') is required with a non-empty title.");

        RuleForEach(x => x.Translations).ChildRules(t =>
        {
            t.RuleFor(x => x.LanguageCode)
                .NotEmpty().WithMessage("Language code is required.")
                .MaximumLength(10).WithMessage("Language code cannot exceed 10 characters.");

            t.RuleFor(x => x.Title)
                .NotEmpty().WithMessage("Course title is required.")
                .MaximumLength(200).WithMessage("Title cannot exceed 200 characters.");

            t.RuleFor(x => x.Description)
                .NotEmpty().WithMessage("Course description is required.")
                .MaximumLength(4000).WithMessage("Description cannot exceed 4000 characters.");

            t.RuleFor(x => x.ShortDescription)
                .MaximumLength(500).WithMessage("Short description cannot exceed 500 characters.");

            t.RuleFor(x => x.WhatYouLearn)
                .MaximumLength(4000).WithMessage("What-you-learn cannot exceed 4000 characters.");
        });
    }

    private static bool HaveValidArabicTranslation(IReadOnlyList<CourseTranslationDto>? translations)
    {
        if (translations is null || translations.Count == 0) return false;
        var ar = translations.FirstOrDefault(t => string.Equals(t.LanguageCode, "ar", StringComparison.OrdinalIgnoreCase));
        return ar is not null && !string.IsNullOrWhiteSpace(ar.Title) && !string.IsNullOrWhiteSpace(ar.Description);
    }
}

public class CreateCourseCommandHandler : ICommandHandler<CreateCourseCommand, AdminCourseDto>
{
    private readonly ICourseService _courseService;

    public CreateCourseCommandHandler(ICourseService courseService)
    {
        _courseService = courseService;
    }

    public Task<Result<AdminCourseDto>> HandleAsync(CreateCourseCommand command, CancellationToken cancellationToken = default)
    {
        return _courseService.CreateAsync(
            command.Slug,
            command.IsPublished,
            command.DisplayOrder,
            command.Translations,
            cancellationToken);
    }
}


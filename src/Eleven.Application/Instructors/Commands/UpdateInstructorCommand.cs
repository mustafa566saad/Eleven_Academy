using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Instructors.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Instructors.Commands;

public record UpdateInstructorCommand(
    Guid Id,
    Guid? UserId,
    int DisplayOrder,
    bool IsActive,
    IReadOnlyList<InstructorTranslationDto> Translations) : ICommand<AdminInstructorDto>;

public class UpdateInstructorCommandValidator : AbstractValidator<UpdateInstructorCommand>
{
    public UpdateInstructorCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Instructor ID is required.");

        RuleFor(x => x.DisplayOrder)
            .GreaterThanOrEqualTo(0).WithMessage("Display order cannot be negative.");

        RuleFor(x => x.Translations)
            .NotEmpty().WithMessage("At least one translation is required.")
            .Must(HaveValidArabicTranslation)
            .WithMessage("Arabic translation ('ar') is required with a non-empty name.");

        RuleForEach(x => x.Translations).ChildRules(t =>
        {
            t.RuleFor(x => x.LanguageCode)
                .NotEmpty().WithMessage("Language code is required.")
                .MaximumLength(10).WithMessage("Language code cannot exceed 10 characters.");

            t.RuleFor(x => x.Name)
                .NotEmpty().WithMessage("Instructor name is required.")
                .MaximumLength(200).WithMessage("Instructor name cannot exceed 200 characters.");

            t.RuleFor(x => x.Bio)
                .MaximumLength(4000).WithMessage("Bio cannot exceed 4000 characters.");

            t.RuleFor(x => x.Specialization)
                .MaximumLength(200).WithMessage("Specialization cannot exceed 200 characters.");
        });
    }

    private static bool HaveValidArabicTranslation(IReadOnlyList<InstructorTranslationDto>? translations)
    {
        if (translations is null || translations.Count == 0) return false;
        var ar = translations.FirstOrDefault(t => string.Equals(t.LanguageCode, "ar", StringComparison.OrdinalIgnoreCase));
        return ar is not null && !string.IsNullOrWhiteSpace(ar.Name);
    }
}

public class UpdateInstructorCommandHandler : ICommandHandler<UpdateInstructorCommand, AdminInstructorDto>
{
    private readonly IInstructorService _instructorService;

    public UpdateInstructorCommandHandler(IInstructorService instructorService)
    {
        _instructorService = instructorService;
    }

    public Task<Result<AdminInstructorDto>> HandleAsync(UpdateInstructorCommand command, CancellationToken cancellationToken = default)
    {
        return _instructorService.UpdateAsync(
            command.Id,
            command.UserId,
            command.DisplayOrder,
            command.IsActive,
            command.Translations,
            cancellationToken);
    }
}

using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.SiteSettings.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.SiteSettings.Commands;

public record UpdateSiteSettingCommand(
    string Key,
    string? ValueType,
    string? Value,
    bool IsPublic,
    string? Description,
    IReadOnlyList<SiteSettingTranslationDto> Translations) : ICommand<SiteSettingDto>;

public class UpdateSiteSettingCommandValidator : AbstractValidator<UpdateSiteSettingCommand>
{
    public UpdateSiteSettingCommandValidator()
    {
        RuleFor(x => x.Key)
            .NotEmpty().WithMessage("Setting key is required.")
            .MaximumLength(100).WithMessage("Setting key cannot exceed 100 characters.");

        RuleFor(x => x.ValueType)
            .MaximumLength(50).WithMessage("ValueType cannot exceed 50 characters.");

        RuleFor(x => x.Value)
            .MaximumLength(4000).WithMessage("Value cannot exceed 4000 characters.");

        RuleFor(x => x.Description)
            .MaximumLength(500).WithMessage("Description cannot exceed 500 characters.");

        RuleFor(x => x.Translations)
            .NotEmpty().WithMessage("At least one translation is required.")
            .Must(HaveValidArabicTranslation)
            .WithMessage("Arabic translation ('ar') is required with a non-empty value.");
    }

    private static bool HaveValidArabicTranslation(IReadOnlyList<SiteSettingTranslationDto>? translations)
    {
        if (translations is null || translations.Count == 0) return false;
        var ar = translations.FirstOrDefault(t => string.Equals(t.LanguageCode, "ar", StringComparison.OrdinalIgnoreCase));
        return ar is not null && !string.IsNullOrWhiteSpace(ar.Value);
    }
}

public class UpdateSiteSettingCommandHandler : ICommandHandler<UpdateSiteSettingCommand, SiteSettingDto>
{
    private readonly ISiteSettingService _siteSettingService;

    public UpdateSiteSettingCommandHandler(ISiteSettingService siteSettingService)
    {
        _siteSettingService = siteSettingService;
    }

    public Task<Result<SiteSettingDto>> HandleAsync(UpdateSiteSettingCommand command, CancellationToken cancellationToken = default)
    {
        return _siteSettingService.UpdateAsync(
            command.Key,
            command.ValueType,
            command.Value,
            command.IsPublic,
            command.Description,
            command.Translations,
            cancellationToken);
    }
}


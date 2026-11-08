namespace Eleven.Application.SiteSettings.DTOs;

/// <summary>
/// Data transfer object for a full site setting with all its bilingual translations.
/// </summary>
public record SiteSettingDto(
    Guid Id,
    string Key,
    string ValueType,
    string? Value,
    bool IsPublic,
    string? Description,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    IReadOnlyList<SiteSettingTranslationDto> Translations);


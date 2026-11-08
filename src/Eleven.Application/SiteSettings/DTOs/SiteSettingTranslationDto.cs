namespace Eleven.Application.SiteSettings.DTOs;

/// <summary>
/// Data transfer object for a localized site setting translation.
/// </summary>
public record SiteSettingTranslationDto(string LanguageCode, string Value);


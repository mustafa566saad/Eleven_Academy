namespace Eleven.Application.SiteSettings.DTOs;

/// <summary>
/// Data transfer object for a localized site setting translation.
/// </summary>
/// <param name="LanguageCode" example="ar">Two-letter language code (e.g. 'ar' or 'en').</param>
/// <param name="Value" example="أكاديمية إليفن">Localized value of the setting.</param>
public record SiteSettingTranslationDto(string LanguageCode, string Value);

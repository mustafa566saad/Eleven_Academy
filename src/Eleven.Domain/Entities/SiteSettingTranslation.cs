using Eleven.Domain.Common;

namespace Eleven.Domain.Entities;

/// <summary>
/// Represents a localized language-specific translation for a SiteSetting.
/// </summary>
public class SiteSettingTranslation : ITranslation
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid SiteSettingId { get; set; }

    /// <summary>
    /// ISO two-letter language code ("ar", "en").
    /// </summary>
    public string LanguageCode { get; set; } = string.Empty;

    /// <summary>
    /// Localized string value.
    /// </summary>
    public string Value { get; set; } = string.Empty;

    public SiteSetting SiteSetting { get; set; } = null!;
}


using Eleven.Domain.Common;

namespace Eleven.Domain.Entities;

/// <summary>
/// Represents a site configuration setting with support for bilingual localized values.
/// </summary>
public class SiteSetting : IAuditable
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>
    /// Unique identifier key for the setting (e.g. "academy.name", "contact.email").
    /// </summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>
    /// Data type of the value (e.g. "Text", "Json", "Number", "Bool").
    /// </summary>
    public string ValueType { get; set; } = "Text";

    /// <summary>
    /// Optional non-translated fallback value or scalar value.
    /// </summary>
    public string? Value { get; set; }

    /// <summary>
    /// Whether this setting is exposed to public unauthenticated callers.
    /// </summary>
    public bool IsPublic { get; set; } = true;

    /// <summary>
    /// Administrative description of the setting's purpose.
    /// </summary>
    public string? Description { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }

    /// <summary>
    /// Localized translations for this setting.
    /// </summary>
    public ICollection<SiteSettingTranslation> Translations { get; set; } = new List<SiteSettingTranslation>();
}

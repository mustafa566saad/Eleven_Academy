namespace Eleven.Domain.Common;

/// <summary>
/// Defines a localized translation entity.
/// </summary>
public interface ITranslation
{
    /// <summary>
    /// Two-letter ISO language code (e.g. "ar", "en").
    /// </summary>
    string LanguageCode { get; }
}

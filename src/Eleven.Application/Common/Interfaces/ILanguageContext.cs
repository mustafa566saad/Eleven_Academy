namespace Eleven.Application.Common.Interfaces;

/// <summary>
/// Provides the resolved language for the current request context (e.g. "ar", "en").
/// </summary>
public interface ILanguageContext
{
    string Language { get; }
}

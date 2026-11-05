using Eleven.Application.Common.Constants;
using Eleven.Application.Common.Interfaces;
using Microsoft.AspNetCore.Http;

namespace Eleven.Api.Services;

/// <summary>
/// Scoped implementation of ILanguageContext, reading the language resolved by LanguageResolutionMiddleware.
/// </summary>
public class LanguageContext : ILanguageContext
{
    public const string ItemKey = "Language";

    private readonly IHttpContextAccessor? _httpContextAccessor;
    private string? _explicitLanguage;

    public LanguageContext(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    /// <summary>
    /// Constructor for testing or standalone execution without an active HttpContext.
    /// </summary>
    public LanguageContext(string language)
    {
        _explicitLanguage = language;
    }

    public string Language
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(_explicitLanguage))
            {
                return _explicitLanguage;
            }

            var httpContext = _httpContextAccessor?.HttpContext;
            if (httpContext is not null &&
                httpContext.Items.TryGetValue(ItemKey, out var item) &&
                item is string lang &&
                !string.IsNullOrWhiteSpace(lang))
            {
                return lang;
            }

            return SupportedLanguages.Default;
        }
    }

    /// <summary>
    /// Allows LanguageResolutionMiddleware to set the resolved language on the current scoped instance.
    /// </summary>
    public void SetLanguage(string language)
    {
        _explicitLanguage = language;
    }
}

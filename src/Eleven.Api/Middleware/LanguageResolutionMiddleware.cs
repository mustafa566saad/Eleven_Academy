using Eleven.Api.Services;
using Eleven.Application.Common.Constants;
using Eleven.Application.Common.Interfaces;

namespace Eleven.Api.Middleware;

/// <summary>
/// Resolves the request language from ?lang= query param or Accept-Language header,
/// falls back to default "ar", and sets the Content-Language response header.
/// </summary>
public class LanguageResolutionMiddleware
{
    private readonly RequestDelegate _next;

    public LanguageResolutionMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, ILanguageContext languageContext)
    {
        var resolvedLanguage = ResolveLanguage(context);

        // Store in HttpContext.Items and scoped LanguageContext
        context.Items[LanguageContext.ItemKey] = resolvedLanguage;
        if (languageContext is LanguageContext concrete)
        {
            concrete.SetLanguage(resolvedLanguage);
        }

        // Set response header
        context.Response.Headers["Content-Language"] = resolvedLanguage;

        await _next(context);
    }

    /// <summary>
    /// Resolves language with priority:
    /// 1. Query parameter (?lang=...)
    /// 2. Accept-Language header (parsed with q-values and regional tag normalization)
    /// 3. Default "ar"
    /// </summary>
    public static string ResolveLanguage(HttpContext context)
    {
        // 1. Query param: ?lang=
        if (context.Request.Query.TryGetValue("lang", out var queryValues))
        {
            var rawQuery = queryValues.ToString();
            if (!string.IsNullOrWhiteSpace(rawQuery))
            {
                var normalized = NormalizeLanguageCode(rawQuery);
                return SupportedLanguages.IsSupported(normalized)
                    ? normalized
                    : SupportedLanguages.Default;
            }
        }

        // 2. Accept-Language header
        var acceptHeader = context.Request.Headers.AcceptLanguage.ToString();
        if (!string.IsNullOrWhiteSpace(acceptHeader))
        {
            var fromHeader = ResolveFromAcceptLanguageHeader(acceptHeader);
            if (fromHeader is not null)
            {
                return fromHeader;
            }
        }

        // 3. Fallback to default
        return SupportedLanguages.Default;
    }

    /// <summary>
    /// Parses an Accept-Language header string, honoring q-values and stripping regional subtags.
    /// Returns the highest quality supported language ("ar" or "en"), or null if none is supported.
    /// </summary>
    public static string? ResolveFromAcceptLanguageHeader(string? headerValue)
    {
        if (string.IsNullOrWhiteSpace(headerValue))
        {
            return null;
        }

        var entries = headerValue.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var candidates = new List<(string Lang, double Quality, int Order)>();

        for (int i = 0; i < entries.Length; i++)
        {
            var entry = entries[i];
            var parts = entry.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 0) continue;

            var rawTag = parts[0].Trim();
            if (string.IsNullOrEmpty(rawTag) || rawTag == "*") continue;

            var quality = 1.0;
            for (int p = 1; p < parts.Length; p++)
            {
                var param = parts[p].Trim();
                if (param.StartsWith("q=", StringComparison.OrdinalIgnoreCase))
                {
                    if (double.TryParse(param[2..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsedQ))
                    {
                        quality = parsedQ;
                    }
                }
            }

            if (quality <= 0.0) continue; // q=0 means unacceptable

            var normalized = NormalizeLanguageCode(rawTag);
            candidates.Add((normalized, quality, i));
        }

        var match = candidates
            .OrderByDescending(c => c.Quality)
            .ThenBy(c => c.Order)
            .FirstOrDefault(c => SupportedLanguages.IsSupported(c.Lang));

        return match != default ? match.Lang : null;
    }

    /// <summary>
    /// Normalizes regional language codes (e.g. "en-US" -> "en", "ar-EG" -> "ar", "AR" -> "ar").
    /// </summary>
    public static string NormalizeLanguageCode(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var trimmed = raw.Trim().ToLowerInvariant();
        var dashIndex = trimmed.IndexOfAny(['-', '_']);
        return dashIndex > 0 ? trimmed[..dashIndex] : trimmed;
    }
}

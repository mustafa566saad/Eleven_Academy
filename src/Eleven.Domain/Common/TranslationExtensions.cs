using Eleven.Domain.Constants;

namespace Eleven.Domain.Common;

public static class TranslationExtensions
{
    /// <summary>
    /// Resolves the most appropriate translation:
    /// 1. Requested language (case-insensitive)
    /// 2. Arabic ("ar") fallback
    /// 3. First available translation in the collection
    /// 4. null if the collection is null or empty.
    /// </summary>
    public static T? GetTranslation<T>(this IEnumerable<T>? translations, string? lang)
        where T : class, ITranslation
    {
        if (translations is null)
        {
            return null;
        }

        var list = translations as IList<T> ?? translations.ToList();
        if (list.Count == 0)
        {
            return null;
        }

        // 1. Requested language
        if (!string.IsNullOrWhiteSpace(lang))
        {
            var match = list.FirstOrDefault(t =>
                string.Equals(t.LanguageCode, lang, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                return match;
            }
        }

        // 2. Default Arabic ("ar") fallback
        var arMatch = list.FirstOrDefault(t =>
            string.Equals(t.LanguageCode, SupportedLanguages.Arabic, StringComparison.OrdinalIgnoreCase));
        if (arMatch is not null)
        {
            return arMatch;
        }

        // 3. First available
        return list.FirstOrDefault();
    }
}

namespace Eleven.Domain.Constants;

public static class SupportedLanguages
{
    public const string Arabic = "ar";
    public const string English = "en";
    public const string Default = Arabic;

    public static readonly IReadOnlyList<string> All = [Arabic, English];

    public static bool IsSupported(string? language) =>
        !string.IsNullOrWhiteSpace(language) &&
        (string.Equals(language, Arabic, StringComparison.OrdinalIgnoreCase) ||
         string.Equals(language, English, StringComparison.OrdinalIgnoreCase));
}

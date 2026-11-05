namespace Eleven.Application.Common.Constants;

public static class SupportedLanguages
{
    public const string Arabic = Eleven.Domain.Constants.SupportedLanguages.Arabic;
    public const string English = Eleven.Domain.Constants.SupportedLanguages.English;
    public const string Default = Eleven.Domain.Constants.SupportedLanguages.Default;

    public static IReadOnlyList<string> All => Eleven.Domain.Constants.SupportedLanguages.All;

    public static bool IsSupported(string? language) =>
        Eleven.Domain.Constants.SupportedLanguages.IsSupported(language);
}

using System.Globalization;
using System.Resources;

namespace Eleven.Application.Admissions;

public static class AdmissionText
{
    private static readonly ResourceManager Resources = new("Eleven.Application.Admissions.Messages", typeof(AdmissionText).Assembly);
    public static string Get(string key, string language)
    {
        var culture = CultureInfo.GetCultureInfo(language == "ar" ? "ar" : "en");
        return Resources.GetString(key, culture) ?? Resources.GetString("Invalid", culture)!;
    }
}

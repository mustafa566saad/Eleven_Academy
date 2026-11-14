using System.ComponentModel.DataAnnotations;

namespace Eleven.Application.Common.Options;

public class AcademyOptions
{
    public const string SectionName = "Academy";

    [Required]
    public string TimeZone { get; set; } = "Africa/Cairo";

    public TimeZoneInfo GetTimeZoneInfo()
    {
        return FindTimeZone(TimeZone);
    }

    public static TimeZoneInfo FindTimeZone(string timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            throw new TimeZoneNotFoundException("Time zone identifier cannot be empty.");
        }

        if (TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out var tz))
        {
            return tz;
        }

        // Cross-platform Windows <-> IANA alias resolution
        if (string.Equals(timeZoneId, "Africa/Cairo", StringComparison.OrdinalIgnoreCase))
        {
            if (TimeZoneInfo.TryFindSystemTimeZoneById("Egypt Standard Time", out var egyptTz))
            {
                return egyptTz;
            }
        }
        else if (string.Equals(timeZoneId, "Egypt Standard Time", StringComparison.OrdinalIgnoreCase))
        {
            if (TimeZoneInfo.TryFindSystemTimeZoneById("Africa/Cairo", out var cairoTz))
            {
                return cairoTz;
            }
        }

        throw new TimeZoneNotFoundException($"The time zone '{timeZoneId}' was not found.");
    }
}


namespace Eleven.Domain.Enrollments;

public static class AcademyDate
{
    public static DateOnly Today(DateTimeOffset utcNow, TimeZoneInfo tz)
    {
        if (tz is null)
        {
            throw new ArgumentNullException(nameof(tz));
        }

        var localTime = TimeZoneInfo.ConvertTime(utcNow, tz);
        return new DateOnly(localTime.Year, localTime.Month, localTime.Day);
    }
}


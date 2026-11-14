using Eleven.Application.Common.Interfaces;

namespace Eleven.Api.IntegrationTests.Helpers;

public class FakeDateTimeProvider : IDateTimeProvider
{
    private DateTimeOffset _utcNow = DateTimeOffset.UtcNow;

    public DateTime UtcNow => _utcNow.UtcDateTime;
    public DateTimeOffset UtcNowOffset => _utcNow;

    public void SetUtcNow(DateTimeOffset utcNow)
    {
        _utcNow = utcNow;
    }

    public void SetUtcNow(DateTime utcNow)
    {
        _utcNow = new DateTimeOffset(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc));
    }

    public void Advance(TimeSpan timeSpan)
    {
        _utcNow = _utcNow.Add(timeSpan);
    }
}


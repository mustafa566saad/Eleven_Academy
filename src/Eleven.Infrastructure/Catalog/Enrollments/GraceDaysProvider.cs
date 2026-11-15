using Eleven.Application.Common.Interfaces;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Eleven.Infrastructure.Catalog.Enrollments;

public class GraceDaysProvider(
    ElevenDbContext dbContext,
    IMemoryCache cache,
    IConfiguration configuration,
    ILogger<GraceDaysProvider> logger) : IGraceDaysProvider
{
    private const string CacheKey = "SiteSetting:GraceDays";
    private const int DefaultGraceDays = 3;

    public async Task<int> GetGraceDaysAsync(CancellationToken cancellationToken = default)
    {
        var ttlSeconds = configuration.GetValue<int>("Access:GraceDaysCacheSeconds", 60);

        if (ttlSeconds > 0 && cache.TryGetValue(CacheKey, out int cachedGraceDays))
        {
            return cachedGraceDays;
        }

        var setting = await dbContext.SiteSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Key == "GraceDays", cancellationToken);

        int graceDays = DefaultGraceDays;
        if (setting is not null && int.TryParse(setting.Value, out var parsed) && parsed >= 0)
        {
            graceDays = parsed;
        }
        else
        {
            logger.LogWarning("SiteSetting 'GraceDays' is missing or invalid; falling back to default {DefaultDays}", DefaultGraceDays);
        }

        if (ttlSeconds > 0)
        {
            cache.Set(CacheKey, graceDays, TimeSpan.FromSeconds(ttlSeconds));
        }

        return graceDays;
    }
}

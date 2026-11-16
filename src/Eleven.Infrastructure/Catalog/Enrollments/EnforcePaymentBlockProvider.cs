using Eleven.Application.Common.Interfaces;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Eleven.Infrastructure.Catalog.Enrollments;

public class EnforcePaymentBlockProvider(
    ElevenDbContext dbContext,
    IMemoryCache cache,
    IConfiguration configuration) : IEnforcePaymentBlockProvider
{
    private const string CacheKey = "SiteSetting:EnforcePaymentBlock";

    public async Task<bool> IsPaymentBlockEnforcedAsync(CancellationToken cancellationToken = default)
    {
        var ttlSeconds = configuration.GetValue<int>("Access:GraceDaysCacheSeconds", 60);

        if (ttlSeconds > 0 && cache.TryGetValue(CacheKey, out bool cachedValue))
        {
            return cachedValue;
        }

        var setting = await dbContext.SiteSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Key == "EnforcePaymentBlock", cancellationToken);

        bool isEnforced = false;
        if (setting is not null && !string.IsNullOrWhiteSpace(setting.Value))
        {
            isEnforced = string.Equals(setting.Value.Trim(), "true", StringComparison.OrdinalIgnoreCase);
        }

        if (ttlSeconds > 0)
        {
            cache.Set(CacheKey, isEnforced, TimeSpan.FromSeconds(ttlSeconds));
        }

        return isEnforced;
    }
}

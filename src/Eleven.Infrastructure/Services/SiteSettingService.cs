using Eleven.Application.Common.Interfaces;
using Eleven.Application.SiteSettings.DTOs;
using Eleven.Application.SiteSettings.Mappers;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Eleven.Infrastructure.Services;

public class SiteSettingService : ISiteSettingService
{
    private readonly ElevenDbContext _dbContext;
    private readonly ILogger<SiteSettingService> _logger;

    public SiteSettingService(
        ElevenDbContext dbContext,
        ILogger<SiteSettingService> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    public async Task<IReadOnlyList<SiteSettingDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var settings = await _dbContext.SiteSettings
            .Include(s => s.Translations)
            .OrderBy(s => s.Key)
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        return SiteSettingMapper.ToDtoList(settings);
    }

    public async Task<SiteSettingDto?> GetByKeyAsync(string key, CancellationToken cancellationToken = default)
    {
        var setting = await _dbContext.SiteSettings
            .Include(s => s.Translations)
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Key == key, cancellationToken);

        return setting is not null ? SiteSettingMapper.ToDto(setting) : null;
    }

    public async Task<Dictionary<string, string>> GetPublicSettingsMapAsync(string language, CancellationToken cancellationToken = default)
    {
        var settings = await _dbContext.SiteSettings
            .Where(s => s.IsPublic)
            .Include(s => s.Translations)
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var setting in settings)
        {
            var translation = setting.Translations.GetTranslation(language);
            var value = translation?.Value ?? setting.Value ?? string.Empty;
            map[setting.Key] = value;
        }

        return map;
    }

    public async Task<Result<SiteSettingDto>> CreateAsync(
        string key,
        string? valueType,
        string? value,
        bool isPublic,
        string? description,
        IReadOnlyList<SiteSettingTranslationDto> translations,
        CancellationToken cancellationToken = default)
    {
        var normalizedKey = key.Trim();

        var exists = await _dbContext.SiteSettings
            .AnyAsync(s => s.Key == normalizedKey, cancellationToken);

        if (exists)
        {
            return Result<SiteSettingDto>.Failure(
                Error.Conflict("SiteSetting.KeyExists", $"A site setting with key '{normalizedKey}' already exists."));
        }

        var arValue = translations
            .FirstOrDefault(t => string.Equals(t.LanguageCode, "ar", StringComparison.OrdinalIgnoreCase))?.Value ?? string.Empty;

        var enValue = translations
            .FirstOrDefault(t => string.Equals(t.LanguageCode, "en", StringComparison.OrdinalIgnoreCase))?.Value;

        if (string.IsNullOrWhiteSpace(enValue))
        {
            enValue = arValue; // Fallback English to Arabic
        }

        var setting = new SiteSetting
        {
            Id = Guid.NewGuid(),
            Key = normalizedKey,
            ValueType = string.IsNullOrWhiteSpace(valueType) ? "Text" : valueType.Trim(),
            Value = value,
            IsPublic = isPublic,
            Description = description,
            CreatedAt = DateTimeOffset.UtcNow,
            Translations = new List<SiteSettingTranslation>
            {
                new()
                {
                    Id = Guid.NewGuid(),
                    LanguageCode = "ar",
                    Value = arValue
                },
                new()
                {
                    Id = Guid.NewGuid(),
                    LanguageCode = "en",
                    Value = enValue
                }
            }
        };

        _dbContext.SiteSettings.Add(setting);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Created new site setting with key {Key}", setting.Key);
        return Result<SiteSettingDto>.Success(SiteSettingMapper.ToDto(setting));
    }

    public async Task<Result<SiteSettingDto>> UpdateAsync(
        string key,
        string? valueType,
        string? value,
        bool isPublic,
        string? description,
        IReadOnlyList<SiteSettingTranslationDto> translations,
        CancellationToken cancellationToken = default)
    {
        var setting = await _dbContext.SiteSettings
            .Include(s => s.Translations)
            .FirstOrDefaultAsync(s => s.Key == key, cancellationToken);

        if (setting is null)
        {
            return Result<SiteSettingDto>.Failure(
                Error.NotFound("SiteSetting.NotFound", $"Site setting with key '{key}' was not found."));
        }

        setting.ValueType = string.IsNullOrWhiteSpace(valueType) ? setting.ValueType : valueType.Trim();
        setting.Value = value;
        setting.IsPublic = isPublic;
        setting.Description = description;
        setting.UpdatedAt = DateTimeOffset.UtcNow;

        var arValue = translations
            .FirstOrDefault(t => string.Equals(t.LanguageCode, "ar", StringComparison.OrdinalIgnoreCase))?.Value ?? string.Empty;

        var enValue = translations
            .FirstOrDefault(t => string.Equals(t.LanguageCode, "en", StringComparison.OrdinalIgnoreCase))?.Value;

        if (string.IsNullOrWhiteSpace(enValue))
        {
            enValue = arValue; // Fallback English to Arabic
        }

        // Update or add Arabic translation
        var arTrans = setting.Translations
            .FirstOrDefault(t => string.Equals(t.LanguageCode, "ar", StringComparison.OrdinalIgnoreCase));
        if (arTrans is not null)
        {
            arTrans.Value = arValue;
        }
        else
        {
            setting.Translations.Add(new SiteSettingTranslation
            {
                Id = Guid.NewGuid(),
                SiteSettingId = setting.Id,
                LanguageCode = "ar",
                Value = arValue
            });
        }

        // Update or add English translation
        var enTrans = setting.Translations
            .FirstOrDefault(t => string.Equals(t.LanguageCode, "en", StringComparison.OrdinalIgnoreCase));
        if (enTrans is not null)
        {
            enTrans.Value = enValue;
        }
        else
        {
            setting.Translations.Add(new SiteSettingTranslation
            {
                Id = Guid.NewGuid(),
                SiteSettingId = setting.Id,
                LanguageCode = "en",
                Value = enValue
            });
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Updated site setting with key {Key}", setting.Key);
        return Result<SiteSettingDto>.Success(SiteSettingMapper.ToDto(setting));
    }

    public async Task<Result> DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        var setting = await _dbContext.SiteSettings
            .Include(s => s.Translations)
            .FirstOrDefaultAsync(s => s.Key == key, cancellationToken);

        if (setting is null)
        {
            return Result.Failure(
                Error.NotFound("SiteSetting.NotFound", $"Site setting with key '{key}' was not found."));
        }

        _dbContext.SiteSettings.Remove(setting);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Deleted site setting with key {Key}", key);
        return Result.Success();
    }
}


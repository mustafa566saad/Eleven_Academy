using Eleven.Application.SiteSettings.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

public interface ISiteSettingService
{
    Task<IReadOnlyList<SiteSettingDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<SiteSettingDto?> GetByKeyAsync(string key, CancellationToken cancellationToken = default);
    Task<Dictionary<string, string>> GetPublicSettingsMapAsync(string language, CancellationToken cancellationToken = default);
    Task<Result<SiteSettingDto>> CreateAsync(string key, string? valueType, string? value, bool isPublic, string? description, IReadOnlyList<SiteSettingTranslationDto> translations, CancellationToken cancellationToken = default);
    Task<Result<SiteSettingDto>> UpdateAsync(string key, string? valueType, string? value, bool isPublic, string? description, IReadOnlyList<SiteSettingTranslationDto> translations, CancellationToken cancellationToken = default);
    Task<Result> DeleteAsync(string key, CancellationToken cancellationToken = default);
}


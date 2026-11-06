using Eleven.Application.SiteSettings.DTOs;
using Eleven.Domain.Entities;
using Riok.Mapperly.Abstractions;

namespace Eleven.Application.SiteSettings.Mappers;

[Mapper]
public static partial class SiteSettingMapper
{
    [MapperIgnoreSource(nameof(SiteSetting.CreatedBy))]
    [MapperIgnoreSource(nameof(SiteSetting.UpdatedBy))]
    public static partial SiteSettingDto ToDto(SiteSetting setting);

    public static partial IReadOnlyList<SiteSettingDto> ToDtoList(IEnumerable<SiteSetting> settings);

    [MapperIgnoreSource(nameof(SiteSettingTranslation.Id))]
    [MapperIgnoreSource(nameof(SiteSettingTranslation.SiteSettingId))]
    [MapperIgnoreSource(nameof(SiteSettingTranslation.SiteSetting))]
    public static partial SiteSettingTranslationDto ToTranslationDto(SiteSettingTranslation translation);
}

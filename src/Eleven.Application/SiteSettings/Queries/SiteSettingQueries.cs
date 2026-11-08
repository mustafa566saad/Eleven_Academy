using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.SiteSettings.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.SiteSettings.Queries;

public record GetSiteSettingsQuery : IQuery<IReadOnlyList<SiteSettingDto>>;

public class GetSiteSettingsQueryHandler : IQueryHandler<GetSiteSettingsQuery, IReadOnlyList<SiteSettingDto>>
{
    private readonly ISiteSettingService _siteSettingService;

    public GetSiteSettingsQueryHandler(ISiteSettingService siteSettingService)
    {
        _siteSettingService = siteSettingService;
    }

    public async Task<Result<IReadOnlyList<SiteSettingDto>>> HandleAsync(GetSiteSettingsQuery query, CancellationToken cancellationToken = default)
    {
        var settings = await _siteSettingService.GetAllAsync(cancellationToken);
        return Result<IReadOnlyList<SiteSettingDto>>.Success(settings);
    }
}

public record GetSiteSettingByKeyQuery(string Key) : IQuery<SiteSettingDto>;

public class GetSiteSettingByKeyQueryHandler : IQueryHandler<GetSiteSettingByKeyQuery, SiteSettingDto>
{
    private readonly ISiteSettingService _siteSettingService;

    public GetSiteSettingByKeyQueryHandler(ISiteSettingService siteSettingService)
    {
        _siteSettingService = siteSettingService;
    }

    public async Task<Result<SiteSettingDto>> HandleAsync(GetSiteSettingByKeyQuery query, CancellationToken cancellationToken = default)
    {
        var setting = await _siteSettingService.GetByKeyAsync(query.Key, cancellationToken);
        if (setting is null)
        {
            return Result<SiteSettingDto>.Failure(Error.NotFound("SiteSetting.NotFound", $"Site setting with key '{query.Key}' was not found."));
        }

        return Result<SiteSettingDto>.Success(setting);
    }
}

public record GetPublicSiteSettingsQuery : IQuery<Dictionary<string, string>>;

public class GetPublicSiteSettingsQueryHandler : IQueryHandler<GetPublicSiteSettingsQuery, Dictionary<string, string>>
{
    private readonly ISiteSettingService _siteSettingService;
    private readonly ILanguageContext _languageContext;

    public GetPublicSiteSettingsQueryHandler(
        ISiteSettingService siteSettingService,
        ILanguageContext languageContext)
    {
        _siteSettingService = siteSettingService;
        _languageContext = languageContext;
    }

    public async Task<Result<Dictionary<string, string>>> HandleAsync(GetPublicSiteSettingsQuery query, CancellationToken cancellationToken = default)
    {
        var map = await _siteSettingService.GetPublicSettingsMapAsync(_languageContext.Language, cancellationToken);
        return Result<Dictionary<string, string>>.Success(map);
    }
}


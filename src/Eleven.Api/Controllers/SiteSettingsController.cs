using Eleven.Application.Common.Dispatcher;
using Eleven.Application.SiteSettings.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Route("api/v{version:apiVersion}/site-settings")]
public class SiteSettingsController : BaseApiController
{
    private readonly IDispatcher _dispatcher;

    public SiteSettingsController(IDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    /// <summary>
    /// Get public site settings as a key-value dictionary resolved for the current language.
    /// Priority: ?lang= query param > Accept-Language header > default "ar".
    /// </summary>
    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType(typeof(Dictionary<string, string>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPublicSettings(CancellationToken cancellationToken)
    {
        var query = new GetPublicSiteSettingsQuery();
        var result = await _dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }
}


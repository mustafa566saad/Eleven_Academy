using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Gallery.DTOs;
using Eleven.Application.Gallery.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Route("api/v{version:apiVersion}/gallery")]
public class GalleryController : BaseApiController
{
    private readonly IDispatcher _dispatcher;

    public GalleryController(IDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    /// <summary>
    /// Get all gallery images ordered by DisplayOrder.
    /// </summary>
    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType(typeof(IReadOnlyList<GalleryDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
    {
        var query = new GetGalleryItemsQuery();
        var result = await _dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }
}

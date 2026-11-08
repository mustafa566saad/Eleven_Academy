using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Faq.DTOs;
using Eleven.Application.Faq.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Route("api/v{version:apiVersion}/faq")]
public class FaqController : BaseApiController
{
    private readonly IDispatcher _dispatcher;

    public FaqController(IDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    /// <summary>
    /// Get published FAQ items resolved for the requested language, ordered by DisplayOrder.
    /// Priority: ?lang= query param > Accept-Language header > default "ar".
    /// </summary>
    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType(typeof(IReadOnlyList<FaqItemDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPublicFaq(CancellationToken cancellationToken)
    {
        var query = new GetPublicFaqItemsQuery();
        var result = await _dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }
}


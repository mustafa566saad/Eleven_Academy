using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Instructors.DTOs;
using Eleven.Application.Instructors.Queries;
using Eleven.Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[AllowAnonymous]
[Route("api/v{version:apiVersion}/instructors")]
public class InstructorsController : BaseApiController
{
    private readonly IDispatcher _dispatcher;

    public InstructorsController(IDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    /// <summary>
    /// Get published active instructors resolved for the requested client language, ordered by display order.
    /// Photo URLs link to the public file endpoint /api/v1/files/{key}.
    /// </summary>
    /// <param name="page">Current page number (1-based, default: 1).</param>
    /// <param name="pageSize">Number of items per page (default: 10, max: 100).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<InstructorDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPublicInstructors(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var query = new GetPublicInstructorsQuery(page, pageSize);
        var result = await _dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }
}

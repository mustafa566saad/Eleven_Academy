using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Me.Cohorts.DTOs;
using Eleven.Application.Me.Cohorts.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/me/cohorts")]
public class MeCohortSessionsController(IDispatcher dispatcher) : BaseApiController
{
    [HttpGet("{cohortId:guid}/sessions")]
    [ProducesResponseType(typeof(IReadOnlyList<StudentCohortSessionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetCohortSessions(
        [FromRoute] Guid cohortId,
        CancellationToken cancellationToken = default)
    {
        var query = new GetMyCohortSessionsQuery(cohortId);
        var result = await dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }
}

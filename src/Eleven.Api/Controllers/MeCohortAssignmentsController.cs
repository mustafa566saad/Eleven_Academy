using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Me.Assignments.DTOs;
using Eleven.Application.Me.Assignments.Queries;
using Eleven.Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/me/cohorts")]
public class MeCohortAssignmentsController(IDispatcher dispatcher) : BaseApiController
{
    [HttpGet("{cohortId:guid}/assignments")]
    [ProducesResponseType(typeof(PagedResult<StudentAssignmentDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetCohortAssignments(
        [FromRoute] Guid cohortId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var query = new GetMyCohortAssignmentsQuery(cohortId, page, pageSize);
        var result = await dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }
}

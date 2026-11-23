using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Me.Assignments.DTOs;
using Eleven.Application.Me.Assignments.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/me/assignments")]
public class MeSubmissionHistoryController(IDispatcher dispatcher) : BaseApiController
{
    [HttpGet("{id:guid}/submissions")]
    [ProducesResponseType(typeof(IReadOnlyList<StudentSubmissionDetailDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetMySubmissions(
        [FromRoute] Guid id,
        CancellationToken cancellationToken = default)
    {
        var query = new GetMyAssignmentSubmissionsQuery(id);
        var result = await dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }
}

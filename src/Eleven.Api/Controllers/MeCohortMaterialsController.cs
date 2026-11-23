using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Me.Cohorts.DTOs;
using Eleven.Application.Me.Cohorts.Queries;
using Eleven.Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/me/cohorts")]
public class MeCohortMaterialsController(IDispatcher dispatcher) : BaseApiController
{
    [HttpGet("{cohortId:guid}/materials")]
    [ProducesResponseType(typeof(PagedResult<StudentMaterialDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetCohortMaterials(
        [FromRoute] Guid cohortId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var query = new GetMyCohortMaterialsQuery(cohortId, page, pageSize);
        var result = await dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }
}

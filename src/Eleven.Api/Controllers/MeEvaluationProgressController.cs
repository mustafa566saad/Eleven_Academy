using Eleven.Application.Evaluations.DTOs;
using Eleven.Application.Evaluations.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/me/evaluations")]
public class MeEvaluationProgressController(
    IStudentProgressQueryService progressQueryService) : BaseApiController
{
    [HttpGet("progress")]
    [ProducesResponseType(typeof(EvaluationProgressResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetProgress(
        [FromQuery] Guid? cohortId = null,
        [FromQuery] DateOnly? from = null,
        [FromQuery] DateOnly? to = null,
        CancellationToken cancellationToken = default)
    {
        var query = new EvaluationProgressQuery(cohortId, from, to);
        var result = await progressQueryService.GetMyProgressAsync(query, cancellationToken);
        return HandleResult(result);
    }
}

using Eleven.Application.Evaluations.DTOs;
using Eleven.Application.Evaluations.Interfaces;
using Eleven.Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/me/evaluations")]
public class MeEvaluationsController(
    IStudentEvaluationQueryService studentEvaluationQueryService) : BaseApiController
{
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<StudentEvaluationListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetMyEvaluations(
        [FromQuery] Guid? cohortId = null,
        [FromQuery] DateOnly? from = null,
        [FromQuery] DateOnly? to = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var query = new StudentEvaluationsQuery(cohortId, from, to, page, pageSize);
        var result = await studentEvaluationQueryService.GetMyEvaluationsAsync(query, cancellationToken);
        return HandleResult(result);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(StudentEvaluationDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(
        [FromRoute] Guid id,
        CancellationToken cancellationToken = default)
    {
        var result = await studentEvaluationQueryService.GetMyEvaluationByIdAsync(id, cancellationToken);
        return HandleResult(result);
    }
}

using Eleven.Application.Evaluations.DTOs;
using Eleven.Application.Evaluations.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/instructor")]
public class InstructorEvaluationsReadController(
    IInstructorEvaluationReadService readService) : BaseApiController
{
    [HttpGet("cohorts/{cohortId:guid}/evaluations")]
    [HasPermission(Permissions.EvaluationsManage)]
    [ProducesResponseType(typeof(PagedResult<InstructorEvaluationListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetCohortEvaluations(
        [FromRoute] Guid cohortId,
        [FromQuery] Guid? studentId = null,
        [FromQuery] Guid? rubricId = null,
        [FromQuery] bool? isVisible = null,
        [FromQuery] DateOnly? from = null,
        [FromQuery] DateOnly? to = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var query = new InstructorEvaluationsQuery(
            studentId,
            rubricId,
            isVisible,
            from,
            to,
            page,
            pageSize);

        var result = await readService.GetCohortEvaluationsAsync(cohortId, query, cancellationToken);
        return HandleResult(result);
    }

    [HttpGet("evaluations/{id:guid}")]
    [HasPermission(Permissions.EvaluationsManage)]
    [ProducesResponseType(typeof(EvaluationDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(
        [FromRoute] Guid id,
        CancellationToken cancellationToken = default)
    {
        var result = await readService.GetByIdAsync(id, cancellationToken);
        return HandleResult(result);
    }
}

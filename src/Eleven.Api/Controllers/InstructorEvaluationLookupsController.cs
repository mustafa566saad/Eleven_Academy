using Eleven.Application.Evaluations.DTOs;
using Eleven.Application.Evaluations.Interfaces;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/instructor")]
public class InstructorEvaluationLookupsController(
    IInstructorEvaluationLookupService lookupService) : BaseApiController
{
    [HttpGet("cohorts/{cohortId:guid}/rubrics")]
    [HasPermission(Permissions.EvaluationsManage)]
    [ProducesResponseType(typeof(IReadOnlyList<CohortRubricLookupDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetCohortRubrics(
        [FromRoute] Guid cohortId,
        CancellationToken cancellationToken = default)
    {
        var result = await lookupService.GetCohortRubricsAsync(cohortId, cancellationToken);
        return HandleResult(result);
    }

    [HttpGet("cohorts/{cohortId:guid}/students")]
    [HasPermission(Permissions.EvaluationsManage)]
    [ProducesResponseType(typeof(IReadOnlyList<CohortEvaluableStudentDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetCohortStudents(
        [FromRoute] Guid cohortId,
        CancellationToken cancellationToken = default)
    {
        var result = await lookupService.GetEvaluableStudentsAsync(cohortId, cancellationToken);
        return HandleResult(result);
    }
}

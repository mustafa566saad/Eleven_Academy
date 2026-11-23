using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Submissions.DTOs;
using Eleven.Application.Submissions.Grade;
using Eleven.Application.Submissions.Queries;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/instructor")]
public class InstructorSubmissionsController(IDispatcher dispatcher) : BaseApiController
{
    [HttpGet("assignments/{id:guid}/submissions")]
    [HasPermission(Permissions.SubmissionsGrade)]
    [ProducesResponseType(typeof(PagedResult<InstructorSubmissionSummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByAssignment(
        [FromRoute] Guid id,
        [FromQuery] bool? graded = null,
        [FromQuery] bool? late = null,
        [FromQuery] string? attempts = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var query = new GetAssignmentSubmissionsQuery(id, graded, late, attempts, page, pageSize);
        var result = await dispatcher.QueryAsync(query, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleCommandResult(result);
        }

        return Ok(result.Value);
    }

    [HttpGet("submissions/{id:guid}")]
    [HasPermission(Permissions.SubmissionsGrade)]
    [ProducesResponseType(typeof(InstructorSubmissionDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(
        [FromRoute] Guid id,
        CancellationToken cancellationToken = default)
    {
        var query = new GetInstructorSubmissionByIdQuery(id);
        var result = await dispatcher.QueryAsync(query, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleCommandResult(result);
        }

        return Ok(result.Value);
    }

    [HttpPatch("submissions/{id:guid}/grade")]
    [HasPermission(Permissions.SubmissionsGrade)]
    [ProducesResponseType(typeof(InstructorSubmissionDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Grade(
        [FromRoute] Guid id,
        [FromBody] GradeSubmissionRequest request,
        CancellationToken cancellationToken = default)
    {
        var command = new GradeSubmissionCommand(id, request.Score, request.Feedback);
        var result = await dispatcher.SendAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleCommandResult(result);
        }

        return Ok(result.Value);
    }

    private IActionResult HandleCommandResult<T>(Result<T> result)
    {
        if (result.Error.Type == ErrorType.Validation)
        {
            var modelState = new ModelStateDictionary();
            if (result.Error.Code == "Validation.Failed")
            {
                var parts = result.Error.Description.Split("; ");
                foreach (var part in parts)
                {
                    var kvp = part.Split(": ", 2);
                    if (kvp.Length == 2)
                    {
                        modelState.AddModelError(kvp[0], kvp[1]);
                    }
                    else
                    {
                        modelState.AddModelError(string.Empty, part);
                    }
                }

                return ValidationProblem(modelState);
            }

            if (result.Error.Code is "Grading.ScoreOutOfRange" or "Grading.ScorePrecision")
            {
                modelState.AddModelError("Score", result.Error.Description);
                return ValidationProblem(modelState);
            }

            if (result.Error.Code == "Grading.FeedbackTooLong")
            {
                modelState.AddModelError("Feedback", result.Error.Description);
                return ValidationProblem(modelState);
            }
        }

        return HandleResult(result);
    }
}

public sealed record GradeSubmissionRequest(decimal Score, string? Feedback = null);

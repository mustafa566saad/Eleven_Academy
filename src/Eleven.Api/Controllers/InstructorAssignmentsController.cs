using Eleven.Application.Assignments.Commands;
using Eleven.Application.Assignments.DTOs;
using Eleven.Application.Assignments.Queries;
using Eleven.Application.Common.Dispatcher;
using Eleven.Domain.Assignments;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/instructor")]
public class InstructorAssignmentsController(IDispatcher dispatcher) : BaseApiController
{
    [HttpPost("cohorts/{cohortId:guid}/assignments")]
    [HasPermission(Permissions.AssignmentsManage)]
    [ProducesResponseType(typeof(AssignmentDetailDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Create(
        Guid cohortId,
        [FromBody] CreateAssignmentRequest request,
        CancellationToken cancellationToken = default)
    {
        var command = new CreateAssignmentCommand(
            cohortId,
            request.Title ?? string.Empty,
            request.Description ?? string.Empty,
            request.DueDate,
            request.MaxScore ?? 100m,
            request.LatePolicy ?? LatePolicy.Accept,
            request.PenaltyPercentPerDay ?? 0m,
            request.MaxPenaltyPercent ?? 0m,
            request.MaxAttempts);

        var result = await dispatcher.SendAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleCommandResult(result);
        }

        return CreatedAtAction(nameof(GetById), new { id = result.Value.Id }, result.Value);
    }

    [HttpGet("cohorts/{cohortId:guid}/assignments")]
    [HasPermission(Permissions.AssignmentsManage)]
    [ProducesResponseType(typeof(PagedResult<AssignmentSummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByCohort(
        Guid cohortId,
        [FromQuery] string? filter = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var query = new GetCohortAssignmentsQuery(cohortId, filter, page, pageSize);
        var result = await dispatcher.QueryAsync(query, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleCommandResult(result);
        }

        return Ok(result.Value);
    }

    [HttpGet("assignments/{id:guid}")]
    [HasPermission(Permissions.AssignmentsManage)]
    [ProducesResponseType(typeof(AssignmentDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var query = new GetAssignmentByIdQuery(id);
        var result = await dispatcher.QueryAsync(query, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleCommandResult(result);
        }

        return Ok(result.Value);
    }

    [HttpPut("assignments/{id:guid}")]
    [HasPermission(Permissions.AssignmentsManage)]
    [ProducesResponseType(typeof(AssignmentDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] UpdateAssignmentRequest request,
        CancellationToken cancellationToken = default)
    {
        var command = new UpdateAssignmentCommand(
            id,
            request.Title ?? string.Empty,
            request.Description ?? string.Empty,
            request.DueDate,
            request.MaxScore ?? 100m,
            request.LatePolicy ?? LatePolicy.Accept,
            request.PenaltyPercentPerDay ?? 0m,
            request.MaxPenaltyPercent ?? 0m,
            request.MaxAttempts);

        var result = await dispatcher.SendAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleCommandResult(result);
        }

        return Ok(result.Value);
    }

    [HttpDelete("assignments/{id:guid}")]
    [HasPermission(Permissions.AssignmentsManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var command = new DeleteAssignmentCommand(id);
        var result = await dispatcher.SendAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleCommandResult(result);
        }

        return NoContent();
    }

    private IActionResult HandleCommandResult<T>(Result<T> result)
    {
        if (result.Error.Type == ErrorType.Validation && result.Error.Code == "Validation.Failed")
        {
            var modelState = new ModelStateDictionary();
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

        return HandleResult(result);
    }
}

public record CreateAssignmentRequest(
    string? Title,
    string? Description,
    DateTimeOffset DueDate,
    decimal? MaxScore = null,
    LatePolicy? LatePolicy = null,
    decimal? PenaltyPercentPerDay = null,
    decimal? MaxPenaltyPercent = null,
    int? MaxAttempts = null);

public record UpdateAssignmentRequest(
    string? Title,
    string? Description,
    DateTimeOffset DueDate,
    decimal? MaxScore = null,
    LatePolicy? LatePolicy = null,
    decimal? PenaltyPercentPerDay = null,
    decimal? MaxPenaltyPercent = null,
    int? MaxAttempts = null);

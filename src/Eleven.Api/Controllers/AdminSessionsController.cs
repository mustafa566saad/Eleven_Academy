using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Sessions.Commands;
using Eleven.Application.Sessions.DTOs;
using Eleven.Application.Sessions.Queries;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/admin")]
public class AdminSessionsController : BaseApiController
{
    private readonly IDispatcher _dispatcher;

    public AdminSessionsController(IDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    /// <summary>
    /// List all sessions for a cohort ordered by DisplayOrder.
    /// </summary>
    /// <param name="cohortId">Cohort unique identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpGet("cohorts/{cohortId:guid}/sessions")]
    [HasPermission(Permissions.SessionsRead)]
    [ProducesResponseType(typeof(IReadOnlyList<AdminSessionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetCohortSessions(Guid cohortId, CancellationToken cancellationToken)
    {
        var query = new GetCohortSessionsQuery(cohortId);
        var result = await _dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Create a new session within a cohort.
    /// </summary>
    /// <param name="cohortId">Cohort unique identifier.</param>
    /// <param name="request">Session creation payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpPost("cohorts/{cohortId:guid}/sessions")]
    [HasPermission(Permissions.SessionsWrite)]
    [ProducesResponseType(typeof(AdminSessionDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Create(
        Guid cohortId,
        [FromBody] CreateSessionRequest request,
        CancellationToken cancellationToken)
    {
        var command = new CreateSessionCommand(
            cohortId,
            request.Title,
            request.Description,
            request.Type,
            request.StartsAt,
            request.EndsAt,
            request.MeetingLink,
            request.Room,
            request.DisplayOrder);

        var result = await _dispatcher.SendAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleResult(result);
        }

        return CreatedAtAction(nameof(GetById), new { id = result.Value.Id }, result.Value);
    }

    /// <summary>
    /// Get an administrative session by ID.
    /// </summary>
    /// <param name="id">Session unique identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpGet("sessions/{id:guid}")]
    [HasPermission(Permissions.SessionsRead)]
    [ProducesResponseType(typeof(AdminSessionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var query = new GetSessionByIdQuery(id);
        var result = await _dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Update an existing session.
    /// </summary>
    /// <param name="id">Session unique identifier.</param>
    /// <param name="request">Session update payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpPut("sessions/{id:guid}")]
    [HasPermission(Permissions.SessionsWrite)]
    [ProducesResponseType(typeof(AdminSessionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] UpdateSessionRequest request,
        CancellationToken cancellationToken)
    {
        var command = new UpdateSessionCommand(
            id,
            request.Title,
            request.Description,
            request.Type,
            request.StartsAt,
            request.EndsAt,
            request.MeetingLink,
            request.Room,
            request.DisplayOrder);

        var result = await _dispatcher.SendAsync(command, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Delete a session by ID.
    /// </summary>
    /// <param name="id">Session unique identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpDelete("sessions/{id:guid}")]
    [HasPermission(Permissions.SessionsDelete)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var command = new DeleteSessionCommand(id);
        var result = await _dispatcher.SendAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleResult(Result.Failure(result.Error));
        }

        return NoContent();
    }

    /// <summary>
    /// Reorder sessions within a specific cohort using the generic scoped reorder helper.
    /// </summary>
    /// <param name="cohortId">Cohort unique identifier.</param>
    /// <param name="request">Payload containing the exact set of session IDs in target display order.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpPut("cohorts/{cohortId:guid}/sessions/reorder")]
    [HasPermission(Permissions.SessionsWrite)]
    [ProducesResponseType(typeof(IReadOnlyList<AdminSessionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Reorder(
        Guid cohortId,
        [FromBody] ReorderSessionsRequest request,
        CancellationToken cancellationToken)
    {
        var command = new ReorderCohortSessionsCommand(cohortId, request.Ids);
        var result = await _dispatcher.SendAsync(command, cancellationToken);
        return HandleResult(result);
    }
}

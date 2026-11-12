using Asp.Versioning;
using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Recordings.Commands;
using Eleven.Application.Recordings.DTOs;
using Eleven.Application.Recordings.Queries;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/admin")]
public class AdminRecordingsController(IDispatcher dispatcher) : BaseApiController
{
    [HttpGet("sessions/{sessionId:guid}/recordings")]
    [HasPermission(Permissions.SessionsRead)]
    [ProducesResponseType(typeof(IReadOnlyList<AdminRecordingDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetSessionRecordings(Guid sessionId, CancellationToken cancellationToken)
    {
        var result = await dispatcher.QueryAsync(new GetSessionRecordingsQuery(sessionId), cancellationToken);
        return HandleResult(result);
    }

    [HttpGet("recordings/{id:guid}")]
    [HasPermission(Permissions.SessionsRead)]
    [ProducesResponseType(typeof(AdminRecordingDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await dispatcher.QueryAsync(new GetRecordingByIdQuery(id), cancellationToken);
        return HandleResult(result);
    }

    [HttpPost("sessions/{sessionId:guid}/recordings")]
    [HasPermission(Permissions.SessionsWrite)]
    [ProducesResponseType(typeof(AdminRecordingDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Create(
        Guid sessionId,
        [FromBody] CreateRecordingRequest request,
        CancellationToken cancellationToken)
    {
        var command = new CreateRecordingCommand(
            sessionId,
            request.Url,
            request.StorageKey,
            request.DurationSeconds);

        var result = await dispatcher.SendAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleResult(result);
        }

        return CreatedAtAction(nameof(GetById), new { id = result.Value.Id }, result.Value);
    }

    [HttpPut("recordings/{id:guid}")]
    [HasPermission(Permissions.SessionsWrite)]
    [ProducesResponseType(typeof(AdminRecordingDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] UpdateRecordingRequest request,
        CancellationToken cancellationToken)
    {
        var command = new UpdateRecordingCommand(
            id,
            request.Url,
            request.StorageKey,
            request.DurationSeconds);

        var result = await dispatcher.SendAsync(command, cancellationToken);
        return HandleResult(result);
    }

    [HttpDelete("recordings/{id:guid}")]
    [HasPermission(Permissions.SessionsDelete)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var result = await dispatcher.SendAsync(new DeleteRecordingCommand(id), cancellationToken);
        return result.IsSuccess ? NoContent() : HandleResult(result);
    }
}

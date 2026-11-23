using Eleven.Application.Attendance.DTOs;
using Eleven.Application.Attendance.Update;
using Eleven.Application.Common.Dispatcher;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/instructor")]
public class InstructorAttendanceController(IDispatcher dispatcher) : BaseApiController
{
    [HttpPatch("attendance/{id:guid}")]
    [HasPermission(Permissions.AttendanceMark)]
    [ProducesResponseType(typeof(AttendanceRecordDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(
        [FromRoute] Guid id,
        [FromBody] UpdateAttendanceRequest request,
        CancellationToken cancellationToken = default)
    {
        var command = new InstructorUpdateAttendanceCommand(id, request.Status, request.Notes);
        var result = await dispatcher.SendAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleCommandResult(result);
        }

        return Ok(result.Value);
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

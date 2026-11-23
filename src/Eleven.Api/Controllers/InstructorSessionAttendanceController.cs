using Eleven.Application.Attendance.DTOs;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/instructor")]
public class InstructorSessionAttendanceController(
    IAttendanceRosterService attendanceRosterService) : BaseApiController
{
    [HttpGet("sessions/{sessionId:guid}/attendance")]
    [HasPermission(Permissions.AttendanceMark)]
    [ProducesResponseType(typeof(SessionRosterDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> GetRoster(
        [FromRoute] Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        var result = await attendanceRosterService.GetRosterAsync(sessionId, cancellationToken);
        return HandleResult(result);
    }
}

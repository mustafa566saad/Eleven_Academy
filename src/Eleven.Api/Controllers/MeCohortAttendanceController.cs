using Eleven.Application.Attendance.DTOs;
using Eleven.Application.Common.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/me/cohorts")]
public class MeCohortAttendanceController(
    IStudentAttendanceQueryService studentAttendanceQueryService) : BaseApiController
{
    [HttpGet("{cohortId:guid}/attendance")]
    [ProducesResponseType(typeof(StudentCohortAttendanceDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetMyAttendance(
        [FromRoute] Guid cohortId,
        [FromQuery] DateTimeOffset? from = null,
        [FromQuery] DateTimeOffset? to = null,
        CancellationToken cancellationToken = default)
    {
        var result = await studentAttendanceQueryService.GetMyAttendanceAsync(
            cohortId,
            from,
            to,
            cancellationToken);

        return HandleResult(result);
    }
}

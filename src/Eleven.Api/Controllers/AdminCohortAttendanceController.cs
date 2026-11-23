using Eleven.Application.Attendance.DTOs;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/admin")]
public class AdminCohortAttendanceController(
    IAttendanceGridQueryService attendanceGridQueryService) : BaseApiController
{
    [HttpGet("cohorts/{cohortId:guid}/attendance")]
    [HasPermission(Permissions.AttendanceRead)]
    [ProducesResponseType(typeof(CohortAttendanceGridDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> GetGrid(
        [FromRoute] Guid cohortId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] DateTimeOffset? from = null,
        [FromQuery] DateTimeOffset? to = null,
        CancellationToken cancellationToken = default)
    {
        var result = await attendanceGridQueryService.GetGridAsync(
            cohortId,
            page,
            pageSize,
            from,
            to,
            cancellationToken);

        return HandleResult(result);
    }
}

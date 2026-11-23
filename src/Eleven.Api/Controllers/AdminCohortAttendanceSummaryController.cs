using Eleven.Application.Attendance.DTOs;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/admin")]
public class AdminCohortAttendanceSummaryController(
    IAttendanceSummaryQueryService attendanceSummaryQueryService) : BaseApiController
{
    [HttpGet("cohorts/{cohortId:guid}/attendance/summary")]
    [HasPermission(Permissions.AttendanceRead)]
    [ProducesResponseType(typeof(CohortAttendanceSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetSummary(
        [FromRoute] Guid cohortId,
        [FromQuery] DateTimeOffset? from = null,
        [FromQuery] DateTimeOffset? to = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? sort = null,
        CancellationToken cancellationToken = default)
    {
        var result = await attendanceSummaryQueryService.GetSummaryAsync(
            cohortId,
            from,
            to,
            page,
            pageSize,
            sort,
            cancellationToken);

        return HandleResult(result);
    }
}

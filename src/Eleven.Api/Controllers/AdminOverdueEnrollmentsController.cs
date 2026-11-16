using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Enrollments.DTOs;
using Eleven.Application.Enrollments.Queries;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/admin/enrollments/overdue")]
public class AdminOverdueEnrollmentsController(IDispatcher dispatcher) : BaseApiController
{
    [HttpGet]
    [HasPermission(Permissions.EnrollmentsRead)]
    [ProducesResponseType(typeof(PagedResult<OverdueEnrollmentDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetOverdue(
        [FromQuery] Guid? cohortId,
        [FromQuery] Guid? studentId,
        [FromQuery] bool? exceedsGrace,
        [FromQuery] int? minDaysOverdue,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var query = new GetOverdueEnrollmentsQuery(cohortId, studentId, exceedsGrace, minDaysOverdue, page, pageSize);
        var result = await dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }
}

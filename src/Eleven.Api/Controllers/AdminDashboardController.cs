using Eleven.Application.Reports.DTOs;
using Eleven.Application.Reports.Interfaces;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/admin/dashboard")]
public class AdminDashboardController(IAdminDashboardService dashboardService) : BaseApiController
{
    /// <summary>
    /// Get admin dashboard KPIs and active cohort fill rates.
    /// </summary>
    [HttpGet]
    [HasPermission(Permissions.ReportsView)]
    [ProducesResponseType(typeof(AdminDashboardResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetDashboard(CancellationToken cancellationToken = default)
    {
        var result = await dashboardService.GetDashboardAsync(cancellationToken);
        return HandleResult(result);
    }
}

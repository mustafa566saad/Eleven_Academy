using Eleven.Application.Notifications.DTOs;
using Eleven.Application.Notifications.Interfaces;
using Eleven.Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/me/announcements")]
public class MeAnnouncementsController(
    IMeAnnouncementQueryService meAnnouncementQueryService) : BaseApiController
{
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<StudentAnnouncementItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetMyAnnouncements(
        [FromQuery] Guid? cohortId = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var query = new StudentAnnouncementsQuery(cohortId, page, pageSize);
        var result = await meAnnouncementQueryService.GetMyAnnouncementsAsync(query, cancellationToken);
        return HandleResult(result);
    }
}

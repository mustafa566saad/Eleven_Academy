using Eleven.Application.Notifications.DTOs;
using Eleven.Application.Notifications.Interfaces;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/admin/announcements")]
public class AdminAnnouncementsPublishController(
    IPublishAnnouncementService publishAnnouncementService) : BaseApiController
{
    [HttpPost("{id:guid}/publish")]
    [HasPermission(Permissions.AnnouncementsWrite)]
    [ProducesResponseType(typeof(PublishAnnouncementResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Publish(
        [FromRoute] Guid id,
        CancellationToken cancellationToken = default)
    {
        var result = await publishAnnouncementService.PublishAsync(id, cancellationToken);
        return HandleResult(result);
    }
}

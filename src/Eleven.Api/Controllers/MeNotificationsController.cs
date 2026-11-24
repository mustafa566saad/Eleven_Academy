using Eleven.Application.Notifications.DTOs;
using Eleven.Application.Notifications.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/me/notifications")]
public class MeNotificationsController(
    IMeNotificationService meNotificationService) : BaseApiController
{
    [HttpGet]
    [ProducesResponseType(typeof(StudentNotificationsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetMyNotifications(
        [FromQuery] bool? isRead = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var query = new StudentNotificationsQuery(isRead, page, pageSize);
        var result = await meNotificationService.GetMyNotificationsAsync(query, cancellationToken);
        return HandleResult(result);
    }

    [HttpPatch("{id:guid}/read")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MarkAsRead(
        [FromRoute] Guid id,
        CancellationToken cancellationToken = default)
    {
        var result = await meNotificationService.MarkAsReadAsync(id, cancellationToken);
        return HandleResult(result);
    }

    [HttpPost("read-all")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> MarkAllAsRead(CancellationToken cancellationToken = default)
    {
        var result = await meNotificationService.MarkAllAsReadAsync(cancellationToken);
        return HandleResult(result);
    }
}

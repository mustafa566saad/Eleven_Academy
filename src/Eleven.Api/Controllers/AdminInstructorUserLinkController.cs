using Eleven.Application.Common.Interfaces;
using Eleven.Application.Instructors.DTOs;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/admin/instructors/{id:guid}/user")]
public class AdminInstructorUserLinkController(
    IInstructorUserLinkService instructorUserLinkService) : BaseApiController
{
    [HttpPut]
    [HasPermission(Permissions.InstructorsWrite)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> LinkUser(
        Guid id,
        [FromBody] LinkInstructorUserRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await instructorUserLinkService.LinkAsync(id, request.UserId, cancellationToken);
        return HandleResult(result);
    }

    [HttpDelete]
    [HasPermission(Permissions.InstructorsWrite)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UnlinkUser(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var result = await instructorUserLinkService.UnlinkAsync(id, cancellationToken);
        return HandleResult(result);
    }
}

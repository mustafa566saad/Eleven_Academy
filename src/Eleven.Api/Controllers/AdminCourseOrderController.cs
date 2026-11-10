using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Courses.Commands;
using Eleven.Application.Courses.DTOs;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/admin/courses/reorder")]
public class AdminCourseOrderController : BaseApiController
{
    private readonly IDispatcher _dispatcher;

    public AdminCourseOrderController(IDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    /// <summary>
    /// Atomically reorders courses using the generic scoped reorder helper inside a RepeatableRead transaction.
    /// </summary>
    /// <param name="request">Payload containing the exact set of course IDs in target display order.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpPut]
    [HasPermission(Permissions.CoursesWrite)]
    [ProducesResponseType(typeof(IReadOnlyList<AdminCourseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Reorder(
        [FromBody] ReorderCoursesRequest request,
        CancellationToken cancellationToken)
    {
        var command = new ReorderCoursesCommand(request.Ids);
        var result = await _dispatcher.SendAsync(command, cancellationToken);
        return HandleResult(result);
    }
}

/// <summary>
/// Payload to reorder courses.
/// </summary>
/// <param name="Ids">Ordered collection of course IDs.</param>
public record ReorderCoursesRequest(
    IReadOnlyList<Guid> Ids);


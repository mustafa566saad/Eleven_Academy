using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Courses.Commands;
using Eleven.Application.Courses.DTOs;
using Eleven.Application.Courses.Queries;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/admin/courses/{id:guid}/instructors")]
public class AdminCourseInstructorsController : BaseApiController
{
    private readonly IDispatcher _dispatcher;

    public AdminCourseInstructorsController(IDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    /// <summary>
    /// Get the ordered list of instructors assigned to a course.
    /// </summary>
    /// <param name="id">Course unique identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpGet]
    [HasPermission(Permissions.CoursesRead)]
    [ProducesResponseType(typeof(IReadOnlyList<CourseInstructorDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAssignedInstructors(Guid id, CancellationToken cancellationToken)
    {
        var query = new GetCourseInstructorsQuery(id);
        var result = await _dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Atomically replaces the instructors assigned to a course with the specified ordered list.
    /// </summary>
    /// <param name="id">Course unique identifier.</param>
    /// <param name="instructorIds">Ordered collection of instructor IDs.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpPut]
    [HasPermission(Permissions.CoursesWrite)]
    [ProducesResponseType(typeof(IReadOnlyList<CourseInstructorDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> AssignInstructors(
        Guid id,
        [FromBody] IReadOnlyList<Guid> instructorIds,
        CancellationToken cancellationToken)
    {
        var command = new AssignCourseInstructorsCommand(id, instructorIds ?? []);
        var result = await _dispatcher.SendAsync(command, cancellationToken);
        return HandleResult(result);
    }
}


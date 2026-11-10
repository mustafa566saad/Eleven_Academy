using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Courses.DTOs;
using Eleven.Application.Courses.Queries;
using Eleven.Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[AllowAnonymous]
[Route("api/v{version:apiVersion}/courses")]
public class CoursesController : BaseApiController
{
    private readonly IDispatcher _dispatcher;

    public CoursesController(IDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    /// <summary>
    /// Retrieve a paginated list of published courses localized for the requested language.
    /// Supports filtering by search keyword (q), assigned instructor, and slug.
    /// </summary>
    /// <param name="q">Search keyword matching course title in resolved language or Arabic.</param>
    /// <param name="instructorId">Filter by instructor unique identifier.</param>
    /// <param name="slug">Filter by unique course slug.</param>
    /// <param name="page">Current page number (1-based, default: 1).</param>
    /// <param name="pageSize">Number of items per page (default: 10, max: 100).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<CourseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetPublicCourses(
        [FromQuery] string? q,
        [FromQuery] Guid? instructorId,
        [FromQuery] string? slug,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var query = new GetPublicCoursesQuery(q, instructorId, slug, page, pageSize);
        var result = await _dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Retrieve full public details of a published course, including its active assigned instructors.
    /// </summary>
    /// <param name="id">Course unique identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(CourseDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPublicCourseById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var query = new GetPublicCourseByIdQuery(id);
        var result = await _dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }
}

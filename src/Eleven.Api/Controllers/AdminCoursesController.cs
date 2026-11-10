using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Courses.Commands;
using Eleven.Application.Courses.DTOs;
using Eleven.Application.Courses.Queries;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/admin/courses")]
public class AdminCoursesController : BaseApiController
{
    private readonly IDispatcher _dispatcher;

    public AdminCoursesController(IDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    /// <summary>
    /// List courses for administration with optional publication status filter and pagination.
    /// </summary>
    /// <param name="isPublished">Optional filter to list only published (true) or unpublished (false) courses.</param>
    /// <param name="page">Current page number (1-based, default: 1).</param>
    /// <param name="pageSize">Number of items per page (default: 10, max: 100).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpGet]
    [HasPermission(Permissions.CoursesRead)]
    [ProducesResponseType(typeof(PagedResult<AdminCourseDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(
        [FromQuery] bool? isPublished,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var query = new GetAdminCoursesQuery(isPublished, page, pageSize);
        var result = await _dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Get an administrative course profile by ID.
    /// </summary>
    /// <param name="id">Course unique identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.CoursesRead)]
    [ProducesResponseType(typeof(AdminCourseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var query = new GetAdminCourseByIdQuery(id);
        var result = await _dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Create a new course with bilingual localized content.
    /// Arabic ('ar') is mandatory; English ('en') is optional with fallback to Arabic.
    /// </summary>
    /// <param name="request">Course creation payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpPost]
    [HasPermission(Permissions.CoursesWrite)]
    [ProducesResponseType(typeof(AdminCourseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create([FromBody] CreateCourseRequest request, CancellationToken cancellationToken)
    {
        var command = new CreateCourseCommand(
            request.Slug,
            request.IsPublished,
            request.DisplayOrder,
            request.Translations);

        var result = await _dispatcher.SendAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleResult(result);
        }

        return CreatedAtAction(nameof(GetById), new { id = result.Value.Id }, result.Value);
    }

    /// <summary>
    /// Update an existing course and localized content.
    /// </summary>
    /// <param name="id">Course unique identifier.</param>
    /// <param name="request">Course update payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.CoursesWrite)]
    [ProducesResponseType(typeof(AdminCourseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateCourseRequest request, CancellationToken cancellationToken)
    {
        var command = new UpdateCourseCommand(
            id,
            request.Slug,
            request.IsPublished,
            request.DisplayOrder,
            request.Translations);

        var result = await _dispatcher.SendAsync(command, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Delete a course by ID. Runs all registered deletion guards; if any guard fails, returns 409 Conflict.
    /// </summary>
    /// <param name="id">Course unique identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.CoursesDelete)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var command = new DeleteCourseCommand(id);
        var result = await _dispatcher.SendAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleResult(Result.Failure(result.Error));
        }

        return NoContent();
    }
}

/// <summary>
/// Payload to create a course.
/// </summary>
/// <param name="Slug">URL-friendly unique course slug.</param>
/// <param name="IsPublished">Whether visible in the public catalog.</param>
/// <param name="DisplayOrder">Sort display order (null automatically appends at the end).</param>
/// <param name="Translations">Localized course content (Arabic 'ar' is required, English 'en' is optional).</param>
public record CreateCourseRequest(
    string Slug,
    bool IsPublished,
    int? DisplayOrder,
    IReadOnlyList<CourseTranslationDto> Translations);

/// <summary>
/// Payload to update an existing course.
/// </summary>
/// <param name="Slug">URL-friendly unique course slug.</param>
/// <param name="IsPublished">Whether visible in the public catalog.</param>
/// <param name="DisplayOrder">Sort display order.</param>
/// <param name="Translations">Localized course content (Arabic 'ar' is required, English 'en' is optional).</param>
public record UpdateCourseRequest(
    string Slug,
    bool IsPublished,
    int DisplayOrder,
    IReadOnlyList<CourseTranslationDto> Translations);


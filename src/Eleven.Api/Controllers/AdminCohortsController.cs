using Eleven.Application.Cohorts.Commands;
using Eleven.Application.Cohorts.DTOs;
using Eleven.Application.Cohorts.Queries;
using Eleven.Application.Common.Dispatcher;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Enums;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/admin/cohorts")]
public class AdminCohortsController : BaseApiController
{
    private readonly IDispatcher _dispatcher;

    public AdminCohortsController(IDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    /// <summary>
    /// List cohorts for administration with optional course and status filters.
    /// </summary>
    /// <param name="courseId">Optional filter by parent course ID.</param>
    /// <param name="status">Optional filter by cohort lifecycle status.</param>
    /// <param name="page">Current page number (1-based, default: 1).</param>
    /// <param name="pageSize">Number of items per page (default: 10, max: 100).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpGet]
    [HasPermission(Permissions.CohortsRead)]
    [ProducesResponseType(typeof(PagedResult<CohortDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(
        [FromQuery] Guid? courseId,
        [FromQuery] CohortStatus? status,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var query = new GetAdminCohortsQuery(courseId, status, page, pageSize);
        var result = await _dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Get an administrative cohort profile by ID.
    /// </summary>
    /// <param name="id">Cohort unique identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.CohortsRead)]
    [ProducesResponseType(typeof(CohortDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var query = new GetAdminCohortByIdQuery(id);
        var result = await _dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Create a new cohort for a course.
    /// </summary>
    /// <param name="request">Cohort creation payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpPost]
    [HasPermission(Permissions.CohortsWrite)]
    [ProducesResponseType(typeof(CohortDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create([FromBody] CreateCohortRequest request, CancellationToken cancellationToken)
    {
        var command = new CreateCohortCommand(
            request.CourseId,
            request.Code,
            request.StartDate,
            request.EndDate,
            request.Capacity,
            request.Status,
            request.Location,
            request.Notes);

        var result = await _dispatcher.SendAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleResult(result);
        }

        return CreatedAtAction(nameof(GetById), new { id = result.Value.Id }, result.Value);
    }

    /// <summary>
    /// Update an existing cohort. EnrolledCount is not writable via the API.
    /// Capacity cannot be lowered below the current EnrolledCount.
    /// </summary>
    /// <param name="id">Cohort unique identifier.</param>
    /// <param name="request">Cohort update payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.CohortsWrite)]
    [ProducesResponseType(typeof(CohortDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateCohortRequest request, CancellationToken cancellationToken)
    {
        var command = new UpdateCohortCommand(
            id,
            request.CourseId,
            request.Code,
            request.StartDate,
            request.EndDate,
            request.Capacity,
            request.Status,
            request.Location,
            request.Notes);

        var result = await _dispatcher.SendAsync(command, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Delete a cohort by ID. Blocked if the cohort has active enrollments (EnrolledCount > 0).
    /// </summary>
    /// <param name="id">Cohort unique identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.CohortsDelete)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var command = new DeleteCohortCommand(id);
        var result = await _dispatcher.SendAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleResult(Result.Failure(result.Error));
        }

        return NoContent();
    }
}

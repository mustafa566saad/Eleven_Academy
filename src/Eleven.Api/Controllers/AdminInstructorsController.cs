using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Instructors.Commands;
using Eleven.Application.Instructors.DTOs;
using Eleven.Application.Instructors.Queries;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using Eleven.Infrastructure.Storage;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/admin/instructors")]
public class AdminInstructorsController : BaseApiController
{
    private readonly IDispatcher _dispatcher;

    public AdminInstructorsController(IDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    /// <summary>
    /// List instructors for administration with optional active status filter and pagination.
    /// </summary>
    /// <param name="isActive">Optional filter to list only active (true) or inactive (false) instructors.</param>
    /// <param name="page">Current page number (1-based, default: 1).</param>
    /// <param name="pageSize">Number of items per page (default: 10, max: 100).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpGet]
    [HasPermission(Permissions.InstructorsRead)]
    [ProducesResponseType(typeof(PagedResult<AdminInstructorDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(
        [FromQuery] bool? isActive,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var query = new GetAdminInstructorsQuery(isActive, page, pageSize);
        var result = await _dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Get an administrative instructor profile by ID.
    /// </summary>
    /// <param name="id">Instructor unique identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.InstructorsRead)]
    [ProducesResponseType(typeof(AdminInstructorDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var query = new GetAdminInstructorByIdQuery(id);
        var result = await _dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Create a new instructor with bilingual localized content.
    /// Arabic ('ar') is mandatory; English ('en') is optional with fallback to Arabic.
    /// </summary>
    /// <param name="request">Instructor creation payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpPost]
    [HasPermission(Permissions.InstructorsWrite)]
    [ProducesResponseType(typeof(AdminInstructorDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create([FromBody] CreateInstructorRequest request, CancellationToken cancellationToken)
    {
        var command = new CreateInstructorCommand(
            request.UserId,
            request.DisplayOrder,
            request.IsActive,
            request.Translations);

        var result = await _dispatcher.SendAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleResult(result);
        }

        return CreatedAtAction(nameof(GetById), new { id = result.Value.Id }, result.Value);
    }

    /// <summary>
    /// Update an existing instructor and localized content.
    /// </summary>
    /// <param name="id">Instructor unique identifier.</param>
    /// <param name="request">Instructor update payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.InstructorsWrite)]
    [ProducesResponseType(typeof(AdminInstructorDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateInstructorRequest request, CancellationToken cancellationToken)
    {
        var command = new UpdateInstructorCommand(
            id,
            request.UserId,
            request.DisplayOrder,
            request.IsActive,
            request.Translations);

        var result = await _dispatcher.SendAsync(command, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Delete an instructor by ID. Runs all registered deletion guards; if any guard fails, returns 409 Conflict.
    /// </summary>
    /// <param name="id">Instructor unique identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.InstructorsDelete)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var command = new DeleteInstructorCommand(id);
        var result = await _dispatcher.SendAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleResult(Result.Failure(result.Error));
        }

        return NoContent();
    }

    /// <summary>
    /// Atomically reorders instructors using the generic scoped reorder helper inside a RepeatableRead transaction.
    /// </summary>
    /// <param name="request">Payload containing the exact set of instructor IDs in target display order.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpPut("reorder")]
    [HasPermission(Permissions.InstructorsWrite)]
    [ProducesResponseType(typeof(IReadOnlyList<AdminInstructorDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Reorder([FromBody] ReorderInstructorsRequest request, CancellationToken cancellationToken)
    {
        var command = new ReorderInstructorsCommand(request.Ids);
        var result = await _dispatcher.SendAsync(command, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Upload or replace an instructor's profile photo (multipart/form-data).
    /// Stores the file under public/instructors, replacing and deleting any old photo.
    /// Images only (.jpg, .jpeg, .png, .webp). SVG and non-images are strictly rejected.
    /// </summary>
    /// <param name="id">Instructor unique identifier.</param>
    /// <param name="request">Form payload containing the image file.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpPost("{id:guid}/photo")]
    [HasPermission(Permissions.InstructorsWrite)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(FileStorageOptions.DefaultMaxFileSizeBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = FileStorageOptions.DefaultMaxFileSizeBytes)]
    [ProducesResponseType(typeof(AdminInstructorDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UploadPhoto(
        Guid id,
        [FromForm] UploadInstructorPhotoRequest request,
        CancellationToken cancellationToken)
    {
        var file = request.File;
        if (file is null || file.Length == 0)
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Instructor.EmptyFile",
                detail: "Image file is required and cannot be empty.",
                type: "https://httpstatuses.com/400");
        }

        await using var stream = file.OpenReadStream();
        var command = new UploadInstructorPhotoCommand(id, stream, file.FileName, file.ContentType);
        var result = await _dispatcher.SendAsync(command, cancellationToken);

        return HandleResult(result);
    }

    /// <summary>
    /// Delete an instructor's profile photo and remove its physical file from storage.
    /// </summary>
    /// <param name="id">Instructor unique identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpDelete("{id:guid}/photo")]
    [HasPermission(Permissions.InstructorsWrite)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeletePhoto(Guid id, CancellationToken cancellationToken)
    {
        var command = new DeleteInstructorPhotoCommand(id);
        var result = await _dispatcher.SendAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleResult(Result.Failure(result.Error));
        }

        return NoContent();
    }
}

/// <summary>
/// Payload to create an instructor.
/// </summary>
/// <param name="UserId">Optional user account link.</param>
/// <param name="DisplayOrder">Sort display order (null automatically appends at the end).</param>
/// <param name="IsActive">Whether visible in the public catalog.</param>
/// <param name="Translations">Localized instructor content (Arabic 'ar' is required, English 'en' is optional).</param>
public record CreateInstructorRequest(
    Guid? UserId,
    int? DisplayOrder,
    bool IsActive,
    IReadOnlyList<InstructorTranslationDto> Translations);

/// <summary>
/// Payload to update an existing instructor.
/// </summary>
/// <param name="UserId">Optional user account link.</param>
/// <param name="DisplayOrder">Sort display order.</param>
/// <param name="IsActive">Whether visible in the public catalog.</param>
/// <param name="Translations">Localized instructor content (Arabic 'ar' is required, English 'en' is optional).</param>
public record UpdateInstructorRequest(
    Guid? UserId,
    int DisplayOrder,
    bool IsActive,
    IReadOnlyList<InstructorTranslationDto> Translations);

/// <summary>
/// Payload to reorder instructors.
/// </summary>
/// <param name="Ids">Ordered collection of instructor IDs.</param>
public record ReorderInstructorsRequest(
    IReadOnlyList<Guid> Ids);

/// <summary>
/// Payload to upload an instructor profile photo.
/// </summary>
/// <param name="File">Image file (jpg/png/webp).</param>
public record UploadInstructorPhotoRequest(
    IFormFile File);

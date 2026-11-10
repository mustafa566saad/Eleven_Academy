using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Courses.Commands;
using Eleven.Application.Courses.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using Eleven.Infrastructure.Storage;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/admin/courses/{id:guid}/thumbnail")]
public class AdminCourseThumbnailController : BaseApiController
{
    private readonly IDispatcher _dispatcher;

    public AdminCourseThumbnailController(IDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    /// <summary>
    /// Upload or replace a course thumbnail image (multipart/form-data).
    /// Stores the file under public/courses, replacing and deleting any old file.
    /// Images only (.jpg, .jpeg, .png, .webp). SVG and non-images are strictly rejected.
    /// </summary>
    /// <param name="id">Course unique identifier.</param>
    /// <param name="request">Form payload containing the image file.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpPost]
    [HasPermission(Permissions.CoursesWrite)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(FileStorageOptions.DefaultMaxFileSizeBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = FileStorageOptions.DefaultMaxFileSizeBytes)]
    [ProducesResponseType(typeof(AdminCourseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UploadThumbnail(
        Guid id,
        [FromForm] UploadCourseThumbnailRequest request,
        CancellationToken cancellationToken)
    {
        if (request?.File is null || request.File.Length == 0)
        {
            return HandleResult(Result<AdminCourseDto>.Failure(
                Error.Validation("File.Empty", "File cannot be empty.")));
        }

        await using var stream = request.File.OpenReadStream();
        var command = new UploadCourseThumbnailCommand(
            id,
            stream,
            request.File.FileName,
            request.File.ContentType);

        var result = await _dispatcher.SendAsync(command, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Delete a course's thumbnail image.
    /// </summary>
    /// <param name="id">Course unique identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpDelete]
    [HasPermission(Permissions.CoursesWrite)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteThumbnail(
        Guid id,
        CancellationToken cancellationToken)
    {
        var command = new DeleteCourseThumbnailCommand(id);
        var result = await _dispatcher.SendAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleResult(Result.Failure(result.Error));
        }

        return NoContent();
    }
}

/// <summary>
/// Payload to upload a course thumbnail image.
/// </summary>
/// <param name="File">Image file (jpg/png/webp).</param>
public record UploadCourseThumbnailRequest(
    IFormFile File);


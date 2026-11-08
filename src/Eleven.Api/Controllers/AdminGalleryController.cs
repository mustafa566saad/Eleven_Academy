using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Gallery.Commands;
using Eleven.Application.Gallery.DTOs;
using Eleven.Application.Gallery.Queries;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using Eleven.Infrastructure.Storage;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/admin/gallery")]
public class AdminGalleryController : BaseApiController
{
    private readonly IDispatcher _dispatcher;

    public AdminGalleryController(IDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    /// <summary>
    /// List all gallery images for administration.
    /// </summary>
    [HttpGet]
    [HasPermission(Permissions.GalleryManage)]
    [ProducesResponseType(typeof(IReadOnlyList<GalleryDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
    {
        var query = new GetGalleryItemsQuery();
        var result = await _dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Upload a new gallery image (multipart/form-data) placed at the end of the order.
    /// Images only (.jpg, .jpeg, .png, .gif, .webp).
    /// </summary>
    [HttpPost]
    [HasPermission(Permissions.GalleryManage)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(FileStorageOptions.DefaultMaxFileSizeBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = FileStorageOptions.DefaultMaxFileSizeBytes)]
    [ProducesResponseType(typeof(GalleryDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Upload([FromForm] UploadGalleryImageRequest request, CancellationToken cancellationToken)
    {
        var file = request.File;
        if (file is null || file.Length == 0)
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Gallery.EmptyFile",
                detail: "Image file is required and cannot be empty.",
                type: "https://httpstatuses.com/400");
        }

        await using var stream = file.OpenReadStream();
        var command = new UploadGalleryImageCommand(stream, file.FileName, file.ContentType);
        var result = await _dispatcher.SendAsync(command, cancellationToken);

        if (result.IsSuccess)
        {
            return Created($"/api/v1/gallery/{result.Value.Id}", result.Value);
        }

        return HandleResult(result);
    }

    /// <summary>
    /// Atomically reorder all gallery items by specifying the complete ordered list of item IDs.
    /// </summary>
    [HttpPut("reorder")]
    [HasPermission(Permissions.GalleryManage)]
    [ProducesResponseType(typeof(IReadOnlyList<GalleryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Reorder([FromBody] ReorderGalleryRequest request, CancellationToken cancellationToken)
    {
        var command = new ReorderGalleryCommand(request.Ids);
        var result = await _dispatcher.SendAsync(command, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Delete a gallery item from the database and remove its stored physical file.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.GalleryManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var command = new DeleteGalleryItemCommand(id);
        var result = await _dispatcher.SendAsync(command, cancellationToken);

        if (!result.IsSuccess)
        {
            return HandleResult(Result.Failure(result.Error));
        }

        return NoContent();
    }
}

/// <summary>
/// Multipart form-data request containing the image file to upload.
/// </summary>
public class UploadGalleryImageRequest
{
    /// <summary>
    /// The image file (.jpg, .jpeg, .png, .gif, .webp).
    /// </summary>
    public IFormFile? File { get; set; }
}

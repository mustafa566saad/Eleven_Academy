using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;

namespace Eleven.Api.Controllers;

[AllowAnonymous]
[Route("api/v{version:apiVersion}/files")]
public class FilesController : BaseApiController
{
    private static readonly FileExtensionContentTypeProvider ContentTypeProvider = new();
    private readonly IFileStorage _fileStorage;
    private readonly IFileAccessService _fileAccessService;
    private readonly ICurrentUserService _currentUserService;

    public FilesController(
        IFileStorage fileStorage,
        IFileAccessService fileAccessService,
        ICurrentUserService currentUserService)
    {
        _fileStorage = fileStorage;
        _fileAccessService = fileAccessService;
        _currentUserService = currentUserService;
    }

    /// <summary>
    /// Stream a stored file subject to authorization.
    /// Public keys (starting with "public/") allow anonymous access and include public Cache-Control headers.
    /// Private keys require authentication and check registered access rules or administrative privileges.
    /// </summary>
    /// <param name="key">The multi-segment storage key of the file.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <response code="200">The file stream with matching Content-Type header.</response>
    /// <response code="400">If the key contains path traversal characters or invalid patterns.</response>
    /// <response code="401">If the file is private and the caller is not authenticated.</response>
    /// <response code="403">If the file is private and the caller lacks required permissions.</response>
    /// <response code="404">If the file key does not exist in storage.</response>
    [HttpGet("{**key}")]
    [ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetFile(string? key, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(key) ||
            key.Contains("..") ||
            key.Contains('\\') ||
            Path.IsPathRooted(key) ||
            key.StartsWith('/') ||
            key.Contains(':'))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid storage key",
                Detail = "Path traversal or invalid characters in key."
            });
        }

        var decision = await _fileAccessService.CanAccessAsync(key, _currentUserService);

        if (decision == FileAccessDecision.RequiresAuthentication)
        {
            Response.Headers.CacheControl = "private, no-store";
            return Unauthorized();
        }

        if (decision == FileAccessDecision.Forbidden)
        {
            Response.Headers.CacheControl = "private, no-store";
            return Forbid();
        }

        if (!await _fileStorage.ExistsAsync(key, cancellationToken))
        {
            return NotFound();
        }

        Response.Headers.Append("X-Content-Type-Options", "nosniff");

        if (!ContentTypeProvider.TryGetContentType(key, out var contentType))
        {
            contentType = "application/octet-stream";
        }

        var stream = await _fileStorage.OpenReadAsync(key, cancellationToken);

        if (FileAccessService.IsPublicKey(key))
        {
            Response.Headers.CacheControl = "public, max-age=86400";
            return File(stream, contentType, enableRangeProcessing: true);
        }

        Response.Headers.CacheControl = "private, no-store";
        return File(stream, contentType, fileDownloadName: Path.GetFileName(key), enableRangeProcessing: true);
    }
}

using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;

namespace Eleven.Api.Controllers;

[AllowAnonymous]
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

    [HttpGet("{**key}")]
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

        if (FileAccessService.IsPublicKey(key))
        {
            Response.Headers.CacheControl = "public, max-age=86400";
        }
        else
        {
            Response.Headers.CacheControl = "private, no-store";
        }

        if (!ContentTypeProvider.TryGetContentType(key, out var contentType))
        {
            contentType = "application/octet-stream";
        }

        var stream = await _fileStorage.OpenReadAsync(key, cancellationToken);
        return File(stream, contentType, enableRangeProcessing: true);
    }
}


using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using Eleven.Infrastructure.Storage;
using Microsoft.Extensions.Logging;

namespace Eleven.Infrastructure.Services;

/// <summary>
/// Reusable entity image asset upload service implementing Pattern 3.
/// Enforces image-only restrictions (jpg/png/webp), signature verification, size limits, and replaces old files.
/// </summary>
public class EntityImageUploadService : IEntityImageUploadService
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp"
    };

    private static readonly HashSet<string> AllowedContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg", "image/png", "image/webp"
    };

    private readonly IFileStorage _fileStorage;
    private readonly ILogger<EntityImageUploadService> _logger;

    public EntityImageUploadService(
        IFileStorage fileStorage,
        ILogger<EntityImageUploadService> logger)
    {
        _fileStorage = fileStorage ?? throw new ArgumentNullException(nameof(fileStorage));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<Result<string>> UploadImageAsync(
        Stream stream,
        string fileName,
        string contentType,
        string folder,
        string? oldFileKey = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return Result<string>.Failure(Error.Validation("Image.FileNameRequired", "File name is required."));
        }

        var extension = Path.GetExtension(fileName);
        if (string.IsNullOrWhiteSpace(extension) || !AllowedExtensions.Contains(extension))
        {
            return Result<string>.Failure(Error.Validation(
                "Image.InvalidExtension",
                "Only image files (.jpg, .jpeg, .png, .webp) are allowed. SVG and non-images are strictly prohibited."));
        }

        if (string.IsNullOrWhiteSpace(contentType) || !AllowedContentTypes.Contains(contentType))
        {
            return Result<string>.Failure(Error.Validation(
                "Image.InvalidContentType",
                "Only image content types (image/jpeg, image/png, image/webp) are allowed."));
        }

        if (stream is null || (stream.CanSeek && stream.Length == 0))
        {
            return Result<string>.Failure(Error.Validation("Image.EmptyFile", "File cannot be empty."));
        }

        if (stream.CanSeek && stream.Length > FileStorageOptions.DefaultMaxFileSizeBytes)
        {
            return Result<string>.Failure(Error.Validation(
                "Image.FileTooLarge",
                $"File size exceeds the maximum limit of {FileStorageOptions.DefaultMaxFileSizeBytes} bytes."));
        }

        // Validate leading magic bytes
        var signatureResult = FileSignatureValidator.Validate(stream, extension);
        if (!signatureResult.IsValid)
        {
            return Result<string>.Failure(Error.Validation(
                "Image.InvalidSignature",
                signatureResult.ErrorMessage ?? "File content does not match a valid image signature."));
        }

        string newFileKey;
        try
        {
            newFileKey = await _fileStorage.SaveAsync(stream, fileName, contentType, folder, cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            return Result<string>.Failure(Error.Validation("Image.UploadFailed", ex.Message));
        }

        // Delete old file if present
        if (!string.IsNullOrWhiteSpace(oldFileKey))
        {
            try
            {
                await _fileStorage.DeleteAsync(oldFileKey, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to delete previous image with key {OldKey} during replacement", oldFileKey);
            }
        }

        _logger.LogInformation("Successfully uploaded entity image with key {NewKey} into {Folder}", newFileKey, folder);
        return Result<string>.Success(newFileKey);
    }

    public async Task<Result> DeleteImageAsync(string? fileKey, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(fileKey))
        {
            return Result.Success();
        }

        try
        {
            await _fileStorage.DeleteAsync(fileKey, cancellationToken);
            _logger.LogInformation("Deleted entity image with key {Key}", fileKey);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to delete entity image with key {Key}", fileKey);
        }

        return Result.Success();
    }
}

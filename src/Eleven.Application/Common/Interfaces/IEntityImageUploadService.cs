using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

/// <summary>
/// Reusable service for validating, storing, replacing, and removing entity image assets.
/// </summary>
public interface IEntityImageUploadService
{
    /// <summary>
    /// Validates an uploaded image stream, saves it under the specified target folder, and deletes any replaced prior file.
    /// Images are restricted to (.jpg, .jpeg, .png, .webp). SVG and non-images are strictly rejected.
    /// </summary>
    /// <param name="stream">The file content stream.</param>
    /// <param name="fileName">Original file name.</param>
    /// <param name="contentType">Reported MIME content type.</param>
    /// <param name="folder">Destination storage folder (e.g. "public/instructors").</param>
    /// <param name="oldFileKey">Optional existing storage key to be deleted upon successful upload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The newly created storage key upon success, or a validation failure.</returns>
    Task<Result<string>> UploadImageAsync(
        Stream stream,
        string fileName,
        string contentType,
        string folder,
        string? oldFileKey = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Safely deletes an existing stored image key if present.
    /// </summary>
    Task<Result> DeleteImageAsync(
        string? fileKey,
        CancellationToken cancellationToken = default);
}

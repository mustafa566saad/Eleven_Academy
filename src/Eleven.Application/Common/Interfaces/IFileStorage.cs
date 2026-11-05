namespace Eleven.Application.Common.Interfaces;

/// <summary>
/// Abstraction for storing, retrieving, and managing files.
/// </summary>
public interface IFileStorage
{
    /// <summary>
    /// Saves a file stream into the specified folder with a randomized unique name.
    /// </summary>
    /// <param name="stream">Content stream to save.</param>
    /// <param name="originalFileName">Original client filename to extract and validate extension.</param>
    /// <param name="contentType">MIME type of the file.</param>
    /// <param name="folder">Logical container folder (e.g. "avatars", "gallery", "materials").</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Unique storage key formatted as "{folder}/{guid}{ext}".</returns>
    Task<string> SaveAsync(Stream stream, string originalFileName, string contentType, string folder, CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens a read stream for the file associated with the specified storage key.
    /// Throws FileNotFoundException if the file does not exist.
    /// </summary>
    Task<Stream> OpenReadAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether a file exists for the given storage key.
    /// </summary>
    Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes the file associated with the specified storage key.
    /// </summary>
    /// <returns>True if the file existed and was deleted; false if it did not exist.</returns>
    Task<bool> DeleteAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// Legacy upload convenience method delegating to SaveAsync.
    /// </summary>
    Task<string> UploadAsync(Stream stream, string fileName, string contentType, CancellationToken cancellationToken = default)
        => SaveAsync(stream, fileName, contentType, "uploads", cancellationToken);

    /// <summary>
    /// Legacy download convenience method returning null when file is not found.
    /// </summary>
    async Task<Stream?> DownloadAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        try
        {
            return await OpenReadAsync(storageKey, cancellationToken);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    /// <summary>
    /// Returns the public or signed access URL for the given file key.
    /// </summary>
    Task<string> GetSignedUrlAsync(string storageKey, TimeSpan expiry, CancellationToken cancellationToken = default)
        => Task.FromResult($"/api/v1/files/{storageKey}");
}

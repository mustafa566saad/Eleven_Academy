using Eleven.Application.Common.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Storage;

public class LocalFileStorage : IFileStorage
{
    private readonly FileStorageOptions _options;
    private readonly ILogger<LocalFileStorage>? _logger;
    private readonly HashSet<string> _allowedExtensions;

    public LocalFileStorage(IOptions<FileStorageOptions> options, ILogger<LocalFileStorage>? logger = null)
        : this(options?.Value ?? new FileStorageOptions(), logger)
    {
    }

    public LocalFileStorage(FileStorageOptions options, ILogger<LocalFileStorage>? logger = null)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _logger = logger;

        _allowedExtensions = new HashSet<string>(
            _options.AllowedExtensions.Select(NormalizeExtension),
            StringComparer.OrdinalIgnoreCase);

        EnsureDirectoryExists(_options.RootPath);
    }

    public async Task<string> SaveAsync(Stream stream, string originalFileName, string contentType, string folder, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);

        ValidateFolder(folder);
        ValidateFileNameAndExtension(originalFileName, out var cleanExtension);

        // Pre-check stream length if seekable
        if (stream.CanSeek && stream.Length > _options.MaxFileSizeBytes)
        {
            throw new InvalidOperationException($"File size ({stream.Length} bytes) exceeds the maximum allowed limit of {_options.MaxFileSizeBytes} bytes.");
        }

        // Validate leading magic bytes for image types before writing to disk
        var signatureResult = FileSignatureValidator.Validate(stream, cleanExtension);
        if (!signatureResult.IsValid)
        {
            throw new InvalidOperationException(signatureResult.ErrorMessage);
        }

        var uniqueId = Guid.NewGuid().ToString("N");
        var cleanFolder = folder.Trim().Trim('/').ToLowerInvariant();
        var key = $"{cleanFolder}/{uniqueId}{cleanExtension}";

        var fullPath = GetFullPathAndEnsureWithinRoot(key);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            EnsureDirectoryExists(directory);
        }

        var tempPath = $"{fullPath}.{Guid.NewGuid():N}.tmp";

        try
        {
            long totalBytes = 0;
            byte[] buffer = new byte[81920];
            int bytesRead;

            using (var fileStream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                while ((bytesRead = await stream.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    totalBytes += bytesRead;
                    if (totalBytes > _options.MaxFileSizeBytes)
                    {
                        throw new InvalidOperationException($"File size exceeds the maximum allowed limit of {_options.MaxFileSizeBytes} bytes.");
                    }

                    await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
                }
            }

            if (File.Exists(fullPath))
            {
                File.Delete(fullPath);
            }

            File.Move(tempPath, fullPath);

            if (_logger is not null && _logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation("Saved file with key {Key} ({Bytes} bytes)", key, totalBytes);
            }
            return key;
        }
        catch
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { /* ignore */ }
            }
            throw;
        }
    }

    public Task<Stream> OpenReadAsync(string key, CancellationToken cancellationToken = default)
    {
        var fullPath = GetFullPathAndEnsureWithinRoot(key);

        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException($"File not found for key: {key}", key);
        }

        Stream stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        return Task.FromResult(stream);
    }

    public Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default)
    {
        var fullPath = GetFullPathAndEnsureWithinRoot(key);
        return Task.FromResult(File.Exists(fullPath));
    }

    public Task<bool> DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        var fullPath = GetFullPathAndEnsureWithinRoot(key);

        if (!File.Exists(fullPath))
        {
            return Task.FromResult(false);
        }

        File.Delete(fullPath);
        if (_logger is not null && _logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("Deleted file with key {Key}", key);
        }
        return Task.FromResult(true);
    }

    private static void ValidateFolder(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            throw new ArgumentException("Folder cannot be empty.", nameof(folder));
        }

        if (folder.Contains('\\'))
        {
            throw new ArgumentException("Folder path cannot contain backslashes.", nameof(folder));
        }

        if (folder.Contains(".."))
        {
            throw new ArgumentException("Path traversal (..) is not allowed in folder path.", nameof(folder));
        }

        if (Path.IsPathRooted(folder) || folder.StartsWith('/') || folder.Contains(':'))
        {
            throw new ArgumentException("Absolute or rooted folder paths are not allowed.", nameof(folder));
        }

        if (folder.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
        {
            throw new ArgumentException("Folder path contains invalid characters.", nameof(folder));
        }
    }

    private void ValidateFileNameAndExtension(string fileName, out string cleanExtension)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new ArgumentException("File name cannot be empty.", nameof(fileName));
        }

        var extension = Path.GetExtension(fileName);
        if (string.IsNullOrWhiteSpace(extension))
        {
            throw new InvalidOperationException("File must have a valid extension and is not allowed.");
        }

        cleanExtension = NormalizeExtension(extension);
        if (!_allowedExtensions.Contains(cleanExtension))
        {
            throw new InvalidOperationException($"File extension '{cleanExtension}' is not allowed.");
        }
    }

    private string GetFullPathAndEnsureWithinRoot(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new ArgumentException("Storage key cannot be empty.", nameof(key));
        }

        if (key.Contains('\\'))
        {
            throw new ArgumentException("Storage key cannot contain backslashes.", nameof(key));
        }

        if (key.Contains(".."))
        {
            throw new ArgumentException("Path traversal (..) is not allowed in storage key.", nameof(key));
        }

        if (Path.IsPathRooted(key) || key.StartsWith('/') || key.Contains(':'))
        {
            throw new ArgumentException("Absolute or rooted paths are not allowed in storage key.", nameof(key));
        }

        var rootFull = Path.GetFullPath(_options.RootPath);
        var normalizedKey = key.Replace('/', Path.DirectorySeparatorChar);
        var targetFull = Path.GetFullPath(Path.Combine(rootFull, normalizedKey));

        if (!targetFull.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(targetFull, rootFull, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Path traversal outside storage root is not allowed.", nameof(key));
        }

        return targetFull;
    }

    private static string NormalizeExtension(string ext)
    {
        var clean = ext.Trim().ToLowerInvariant();
        return clean.StartsWith('.') ? clean : $".{clean}";
    }

    private static void EnsureDirectoryExists(string path)
    {
        var full = Path.GetFullPath(path);
        if (!Directory.Exists(full))
        {
            Directory.CreateDirectory(full);
        }
    }
}

using System.Text;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Application.Common.Uploads;
using Eleven.Domain.Common;
using Eleven.Infrastructure.Storage;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Catalog.Materials;

public class UploadService(
    IFileStorage fileStorage,
    IOptions<UploadPolicyOptions> policyOptions,
    ILogger<UploadService> logger) : IUploadService
{
    private const int CopyBufferSize = 81920;
    private const int MaxOriginalFileNameLength = 200;

    public async Task<Result<StoredFile>> SaveAsync(
        UploadCategory category,
        string folder,
        Stream stream,
        string fileName,
        CancellationToken ct = default)
    {
        // 1. Folder check: must start with "private/" and contain no traversal
        var folderValidation = ValidateFolder(folder, out var cleanFolder);
        if (folderValidation is not null)
        {
            return Result.Failure<StoredFile>(folderValidation);
        }

        // 2. Sanitize original file name and validate extension against policy
        var sanitizedName = SanitizeFileName(fileName);
        var rawExt = Path.GetExtension(sanitizedName);
        if (string.IsNullOrWhiteSpace(rawExt))
        {
            return Result.Failure<StoredFile>(
                Error.Validation("Upload.ExtensionNotAllowed", "Uploaded file must have a valid extension."));
        }

        var ext = rawExt.ToLowerInvariant();
        var policy = policyOptions.Value.GetPolicy(category);

        var isAllowed = !UploadPolicyOptions.ForbiddenExtensions.Contains(ext) &&
            policy.AllowedExtensions.Any(e =>
                string.Equals(UploadPolicyOptionsValidator.NormalizeExtension(e), ext, StringComparison.OrdinalIgnoreCase));

        if (!isAllowed)
        {
            return Result.Failure<StoredFile>(
                Error.Validation("Upload.ExtensionNotAllowed", $"File extension '{ext}' is not allowed for {category}."));
        }

        if (stream is null || !stream.CanRead)
        {
            return Result.Failure<StoredFile>(
                Error.Validation("Upload.EmptyFile", "A non-empty readable file stream is required."));
        }

        // 3. Copy to temp file while counting bytes and enforcing MaxBytes BEFORE storage
        var tempPath = Path.Combine(Path.GetTempPath(), $"eleven_upload_{Guid.NewGuid():N}.tmp");
        try
        {
            long totalBytes = 0;
            await using (var tempStream = new FileStream(
                tempPath,
                FileMode.CreateNew,
                FileAccess.ReadWrite,
                FileShare.None,
                CopyBufferSize,
                useAsync: true))
            {
                var buffer = new byte[CopyBufferSize];
                int bytesRead;
                while ((bytesRead = await stream.ReadAsync(buffer, ct)) > 0)
                {
                    totalBytes += bytesRead;
                    if (totalBytes > policy.MaxBytes)
                    {
                        return Result.Failure<StoredFile>(
                            Error.Validation(
                                "Upload.FileTooLarge",
                                $"File size exceeds the maximum allowed limit of {policy.MaxBytes} bytes for {category}."));
                    }

                    await tempStream.WriteAsync(buffer.AsMemory(0, bytesRead), ct);
                }

                if (totalBytes == 0)
                {
                    return Result.Failure<StoredFile>(
                        Error.Validation("Upload.EmptyFile", "Uploaded file cannot be empty."));
                }

                // 4. Validate content matches extension
                tempStream.Position = 0;
                var signature = DocumentSignatureValidator.Validate(tempStream, ext);
                if (!signature.IsValid)
                {
                    return Result.Failure<StoredFile>(
                        Error.Validation("Upload.ContentMismatch", signature.ErrorMessage ?? "File content does not match its extension."));
                }

                // 5. Store via IFileStorage using a randomized safe name (never the client filename)
                var contentType = ResolveContentType(ext);
                tempStream.Position = 0;

                try
                {
                    var key = await fileStorage.SaveAsync(tempStream, $"upload{ext}", contentType, cleanFolder, ct);
                    return Result.Success(new StoredFile(key, sanitizedName, totalBytes, contentType));
                }
                catch (InvalidOperationException ex)
                {
                    return Result.Failure<StoredFile>(
                        Error.Validation("Upload.StorageRejected", ex.Message));
                }
            }
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to clean up temporary upload file.");
            }
        }
    }

    public async Task DeleteAsync(IEnumerable<string> keys, CancellationToken ct = default)
    {
        if (keys is null)
        {
            return;
        }

        foreach (var key in keys)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                continue;
            }

            try
            {
                await fileStorage.DeleteAsync(key, ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Best-effort file deletion failed for key {Key}", key);
            }
        }
    }

    public static string SanitizeFileName(string? rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName))
        {
            return "file";
        }

        var sb = new StringBuilder(Math.Min(rawName.Length, MaxOriginalFileNameLength));
        foreach (var ch in rawName)
        {
            if (ch is '/' or '\\' or '"' or '\'' or '\r' or '\n' || ch < 0x20 || ch == 0x7F)
            {
                continue;
            }

            sb.Append(ch);
        }

        var cleaned = sb.ToString().Trim();
        if (string.IsNullOrEmpty(cleaned))
        {
            return "file";
        }

        if (cleaned.Length <= MaxOriginalFileNameLength)
        {
            return cleaned;
        }

        var ext = Path.GetExtension(cleaned);
        if (!string.IsNullOrEmpty(ext) && ext.Length < MaxOriginalFileNameLength)
        {
            var maxBaseLen = MaxOriginalFileNameLength - ext.Length;
            var baseName = cleaned[..^ext.Length];
            return string.Concat(baseName.AsSpan(0, Math.Min(baseName.Length, maxBaseLen)), ext);
        }

        return cleaned[..MaxOriginalFileNameLength];
    }

    private static Error? ValidateFolder(string folder, out string cleanFolder)
    {
        cleanFolder = string.Empty;

        if (string.IsNullOrWhiteSpace(folder))
        {
            return Error.Validation("Upload.InvalidFolder", "Upload folder is required.");
        }

        var trimmed = folder.Trim().Trim('/');
        if (trimmed.Contains('\\') || trimmed.Contains("..") || trimmed.Contains(':') ||
            !trimmed.StartsWith("private/", StringComparison.OrdinalIgnoreCase))
        {
            return Error.Validation("Upload.InvalidFolder", "Upload folder must start with 'private/' and cannot contain path traversal.");
        }

        var subPath = trimmed["private/".Length..];
        if (string.IsNullOrWhiteSpace(subPath))
        {
            return Error.Validation("Upload.InvalidFolder", "Upload folder must specify a target subfolder under 'private/'.");
        }

        cleanFolder = trimmed.ToLowerInvariant();
        return null;
    }

    private static string ResolveContentType(string ext) => ext switch
    {
        ".pdf" => "application/pdf",
        ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ".pptx" => "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        ".txt" => "text/plain",
        ".zip" => "application/zip",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        ".mp4" => "video/mp4",
        _ => "application/octet-stream"
    };
}

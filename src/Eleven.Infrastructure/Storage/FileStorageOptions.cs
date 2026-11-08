namespace Eleven.Infrastructure.Storage;

public class FileStorageOptions
{
    public const string SectionName = "FileStorage";

    /// <summary>
    /// Default maximum allowed file size in bytes (10 MB).
    /// </summary>
    public const long DefaultMaxFileSizeBytes = 10 * 1024 * 1024;

    /// <summary>
    /// Local root path on disk where files are stored.
    /// </summary>
    public string RootPath { get; set; } = "Storage";

    /// <summary>
    /// Maximum allowed file size in bytes. Default: 10 MB (10 * 1024 * 1024).
    /// </summary>
    public long MaxFileSizeBytes { get; set; } = DefaultMaxFileSizeBytes;

    /// <summary>
    /// Allowed file extensions (e.g. [".jpg", ".png", ".pdf"]).
    /// </summary>
    public string[] AllowedExtensions { get; set; } = [
        ".jpg", ".jpeg", ".png", ".gif", ".webp",
        ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx",
        ".zip", ".mp4"
    ];
}


using Eleven.Application.Common.Uploads;

namespace Eleven.Application.Common.Options;

public class UploadCategoryPolicy
{
    public string[] AllowedExtensions { get; set; } = [];
    public long MaxBytes { get; set; }
    public int MaxFiles { get; set; } = 1;
}

public class UploadPolicyOptions
{
    public const string SectionName = "Uploads";

    public static readonly IReadOnlySet<string> ForbiddenExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".dll", ".bat", ".cmd", ".com", ".msi", ".scr", ".ps1", ".sh",
        ".html", ".htm", ".svg",
        ".js", ".mjs", ".cjs", ".php", ".phtml", ".asp", ".aspx", ".jsp", ".vbs", ".jar"
    };

    public UploadCategoryPolicy Materials { get; set; } = new()
    {
        AllowedExtensions = [".pdf", ".docx", ".pptx", ".xlsx", ".txt", ".zip", ".png", ".jpg", ".webp", ".mp4"],
        MaxBytes = 50L * 1024 * 1024,
        MaxFiles = 1
    };

    public UploadCategoryPolicy AssignmentAttachments { get; set; } = new()
    {
        AllowedExtensions = [".pdf", ".docx", ".pptx", ".xlsx", ".txt", ".zip", ".png", ".jpg", ".webp"],
        MaxBytes = 25L * 1024 * 1024,
        MaxFiles = 10
    };

    public UploadCategoryPolicy SubmissionAttachments { get; set; } = new()
    {
        AllowedExtensions = [".pdf", ".docx", ".pptx", ".xlsx", ".txt", ".zip", ".png", ".jpg", ".webp"],
        MaxBytes = 10L * 1024 * 1024,
        MaxFiles = 5
    };

    public UploadCategoryPolicy GetPolicy(UploadCategory category) => category switch
    {
        UploadCategory.Materials => Materials,
        UploadCategory.AssignmentAttachments => AssignmentAttachments,
        UploadCategory.SubmissionAttachments => SubmissionAttachments,
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, "Unknown upload category.")
    };
}

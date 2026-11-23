namespace Eleven.Application.Common.Uploads;

public sealed record StoredFile(
    string Key,
    string OriginalFileName,
    long SizeBytes,
    string ContentType);

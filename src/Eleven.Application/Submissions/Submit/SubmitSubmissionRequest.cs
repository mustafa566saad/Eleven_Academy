namespace Eleven.Application.Submissions.Submit;

public sealed record SubmissionUploadFile(Stream Stream, string FileName);

public sealed record SubmitSubmissionRequest(
    string? ResponseText,
    IReadOnlyList<SubmissionUploadFile> Files);

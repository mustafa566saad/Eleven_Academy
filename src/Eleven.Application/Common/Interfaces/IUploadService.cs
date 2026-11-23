using Eleven.Application.Common.Uploads;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

/// <summary>
/// Shared upload pipeline enforcing folder scoping, category extension allowlists,
/// streaming byte limits, file signature inspection, filename sanitization, and storage delegation.
/// </summary>
public interface IUploadService
{
    Task<Result<StoredFile>> SaveAsync(
        UploadCategory category,
        string folder,
        Stream stream,
        string fileName,
        CancellationToken ct = default);

    Task DeleteAsync(IEnumerable<string> keys, CancellationToken ct = default);
}

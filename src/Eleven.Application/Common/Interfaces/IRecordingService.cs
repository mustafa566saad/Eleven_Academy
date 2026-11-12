using Eleven.Application.Recordings.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

public interface IRecordingService
{
    Task<Result<IReadOnlyList<AdminRecordingDto>>> GetSessionRecordingsAsync(
        Guid sessionId,
        CancellationToken cancellationToken = default);

    Task<Result<AdminRecordingDto>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Result<AdminRecordingDto>> CreateAsync(
        Guid sessionId,
        string? url,
        string? storageKey,
        int? durationSeconds,
        CancellationToken cancellationToken = default);

    Task<Result<AdminRecordingDto>> UpdateAsync(
        Guid id,
        string? url,
        string? storageKey,
        int? durationSeconds,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default);
}

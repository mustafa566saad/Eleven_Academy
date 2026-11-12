using Eleven.Application.Common.Interfaces;
using Eleven.Application.Recordings;
using Eleven.Application.Recordings.DTOs;
using Eleven.Application.Recordings.Mappers;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Eleven.Infrastructure.Catalog;

public class RecordingService : IRecordingService
{
    private readonly ElevenDbContext _dbContext;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly ILogger<RecordingService> _logger;

    public RecordingService(
        ElevenDbContext dbContext,
        IDateTimeProvider dateTimeProvider,
        ILogger<RecordingService> logger)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _dateTimeProvider = dateTimeProvider ?? throw new ArgumentNullException(nameof(dateTimeProvider));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<Result<IReadOnlyList<AdminRecordingDto>>> GetSessionRecordingsAsync(
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        var sessionExists = await _dbContext.Sessions
            .AnyAsync(s => s.Id == sessionId, cancellationToken);

        if (!sessionExists)
        {
            return Result.Failure<IReadOnlyList<AdminRecordingDto>>(
                Error.NotFound("Session.NotFound", $"Session with ID '{sessionId}' was not found."));
        }

        var recordings = await _dbContext.Recordings
            .AsNoTracking()
            .Where(r => r.SessionId == sessionId)
            .OrderBy(r => r.CreatedAt)
            .ToListAsync(cancellationToken);

        var dtos = recordings.Select(RecordingMapper.ToAdminDto).ToList();
        return Result.Success<IReadOnlyList<AdminRecordingDto>>(dtos);
    }

    public async Task<Result<AdminRecordingDto>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var recording = await _dbContext.Recordings
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

        if (recording is null)
        {
            return Result.Failure<AdminRecordingDto>(
                Error.NotFound("Recording.NotFound", $"Recording with ID '{id}' was not found."));
        }

        return Result.Success(RecordingMapper.ToAdminDto(recording));
    }

    public async Task<Result<AdminRecordingDto>> CreateAsync(
        Guid sessionId,
        string? url,
        string? storageKey,
        int? durationSeconds,
        CancellationToken cancellationToken = default)
    {
        var sessionExists = await _dbContext.Sessions
            .AnyAsync(s => s.Id == sessionId, cancellationToken);

        if (!sessionExists)
        {
            return Result.Failure<AdminRecordingDto>(
                Error.NotFound("Session.NotFound", $"Session with ID '{sessionId}' was not found."));
        }

        var validationResult = RecordingRules.ValidateSource(url, storageKey, durationSeconds);
        if (!validationResult.IsSuccess)
        {
            return Result.Failure<AdminRecordingDto>(validationResult.Error);
        }

        var recording = new Recording
        {
            Id = Guid.NewGuid(),
            SessionId = sessionId,
            Url = !string.IsNullOrWhiteSpace(url) ? url.Trim() : null,
            StorageKey = !string.IsNullOrWhiteSpace(storageKey) ? storageKey.Trim() : null,
            DurationSeconds = durationSeconds,
            CreatedAt = _dateTimeProvider.UtcNow
        };

        _dbContext.Recordings.Add(recording);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Created recording {Id} for session {SessionId}", recording.Id, sessionId);
        return Result.Success(RecordingMapper.ToAdminDto(recording));
    }

    public async Task<Result<AdminRecordingDto>> UpdateAsync(
        Guid id,
        string? url,
        string? storageKey,
        int? durationSeconds,
        CancellationToken cancellationToken = default)
    {
        var recording = await _dbContext.Recordings
            .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

        if (recording is null)
        {
            return Result.Failure<AdminRecordingDto>(
                Error.NotFound("Recording.NotFound", $"Recording with ID '{id}' was not found."));
        }

        var validationResult = RecordingRules.ValidateSource(url, storageKey, durationSeconds);
        if (!validationResult.IsSuccess)
        {
            return Result.Failure<AdminRecordingDto>(validationResult.Error);
        }

        recording.Url = !string.IsNullOrWhiteSpace(url) ? url.Trim() : null;
        recording.StorageKey = !string.IsNullOrWhiteSpace(storageKey) ? storageKey.Trim() : null;
        recording.DurationSeconds = durationSeconds;
        recording.UpdatedAt = _dateTimeProvider.UtcNow;

        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Updated recording {Id}", recording.Id);
        return Result.Success(RecordingMapper.ToAdminDto(recording));
    }

    public async Task<Result> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var recording = await _dbContext.Recordings
            .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

        if (recording is null)
        {
            return Result.Failure(
                Error.NotFound("Recording.NotFound", $"Recording with ID '{id}' was not found."));
        }

        recording.IsDeleted = true;
        recording.DeletedAt = _dateTimeProvider.UtcNow;

        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Soft-deleted recording {Id}", recording.Id);
        return Result.Success();
    }
}

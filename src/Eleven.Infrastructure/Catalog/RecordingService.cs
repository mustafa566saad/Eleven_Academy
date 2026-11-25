using Eleven.Application.Common.Interfaces;
using Eleven.Application.Recordings;
using Eleven.Application.Recordings.DTOs;
using Eleven.Application.Recordings.Mappers;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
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
    private readonly ICurrentUserService _currentUserService;
    private readonly IInstructorOwnershipService _ownershipService;

    public RecordingService(
        ElevenDbContext dbContext,
        IDateTimeProvider dateTimeProvider,
        ILogger<RecordingService> logger,
        ICurrentUserService currentUserService,
        IInstructorOwnershipService ownershipService)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _dateTimeProvider = dateTimeProvider ?? throw new ArgumentNullException(nameof(dateTimeProvider));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
        _ownershipService = ownershipService ?? throw new ArgumentNullException(nameof(ownershipService));
    }

    private async Task<Result?> EnsureCohortAccessIfScopedAsync(Guid cohortId, CancellationToken cancellationToken)
    {
        if (!_currentUserService.IsAuthenticated
            || _currentUserService.HasPermission(Permissions.CohortsAccessAny)
            || _currentUserService.Roles.Contains(Roles.Admin, StringComparer.OrdinalIgnoreCase)
            || _currentUserService.Roles.Contains(Roles.SuperAdmin, StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }

        var check = await _ownershipService.EnsureCanManageCohortAsync(cohortId, cancellationToken);
        return check.IsSuccess ? null : check;
    }

    public async Task<Result<IReadOnlyList<AdminRecordingDto>>> GetSessionRecordingsAsync(
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        var session = await _dbContext.Sessions
            .AsNoTracking()
            .Where(s => s.Id == sessionId)
            .Select(s => new { s.Id, s.CohortId })
            .FirstOrDefaultAsync(cancellationToken);

        if (session is null)
        {
            return Result.Failure<IReadOnlyList<AdminRecordingDto>>(
                Error.NotFound("Session.NotFound", $"Session with ID '{sessionId}' was not found."));
        }

        if (await EnsureCohortAccessIfScopedAsync(session.CohortId, cancellationToken) is { } denied)
        {
            return Result.Failure<IReadOnlyList<AdminRecordingDto>>(denied.Error);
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
            .Include(r => r.Session)
            .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

        if (recording is null)
        {
            return Result.Failure<AdminRecordingDto>(
                Error.NotFound("Recording.NotFound", $"Recording with ID '{id}' was not found."));
        }

        if (recording.Session is not null
            && await EnsureCohortAccessIfScopedAsync(recording.Session.CohortId, cancellationToken) is { } denied)
        {
            return Result.Failure<AdminRecordingDto>(denied.Error);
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
        var session = await _dbContext.Sessions
            .AsNoTracking()
            .Where(s => s.Id == sessionId)
            .Select(s => new { s.Id, s.CohortId })
            .FirstOrDefaultAsync(cancellationToken);

        if (session is null)
        {
            return Result.Failure<AdminRecordingDto>(
                Error.NotFound("Session.NotFound", $"Session with ID '{sessionId}' was not found."));
        }

        if (await EnsureCohortAccessIfScopedAsync(session.CohortId, cancellationToken) is { } denied)
        {
            return Result.Failure<AdminRecordingDto>(denied.Error);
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
            .Include(r => r.Session)
            .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

        if (recording is null)
        {
            return Result.Failure<AdminRecordingDto>(
                Error.NotFound("Recording.NotFound", $"Recording with ID '{id}' was not found."));
        }

        if (recording.Session is not null
            && await EnsureCohortAccessIfScopedAsync(recording.Session.CohortId, cancellationToken) is { } denied)
        {
            return Result.Failure<AdminRecordingDto>(denied.Error);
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
            .Include(r => r.Session)
            .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

        if (recording is null)
        {
            return Result.Failure(
                Error.NotFound("Recording.NotFound", $"Recording with ID '{id}' was not found."));
        }

        if (recording.Session is not null
            && await EnsureCohortAccessIfScopedAsync(recording.Session.CohortId, cancellationToken) is { } denied)
        {
            return denied;
        }

        recording.IsDeleted = true;
        recording.DeletedAt = _dateTimeProvider.UtcNow;

        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Soft-deleted recording {Id}", recording.Id);
        return Result.Success();
    }
}

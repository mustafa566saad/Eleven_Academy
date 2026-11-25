using Eleven.Application.Common.Interfaces;
using Eleven.Application.Sessions.DTOs;
using Eleven.Application.Sessions.Mappers;
using Eleven.Domain.Catalog;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Eleven.Infrastructure.Catalog;

public class SessionService : ISessionService
{
    private readonly ElevenDbContext _dbContext;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly IDisplayOrderReorderer _displayOrderReorderer;
    private readonly ILogger<SessionService> _logger;
    private readonly ICurrentUserService _currentUserService;
    private readonly IInstructorOwnershipService _ownershipService;

    public SessionService(
        ElevenDbContext dbContext,
        IDateTimeProvider dateTimeProvider,
        IDisplayOrderReorderer displayOrderReorderer,
        ILogger<SessionService> logger,
        ICurrentUserService currentUserService,
        IInstructorOwnershipService ownershipService)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _dateTimeProvider = dateTimeProvider ?? throw new ArgumentNullException(nameof(dateTimeProvider));
        _displayOrderReorderer = displayOrderReorderer ?? throw new ArgumentNullException(nameof(displayOrderReorderer));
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

    public async Task<Result<IReadOnlyList<AdminSessionDto>>> GetCohortSessionsAsync(
        Guid cohortId,
        CancellationToken cancellationToken = default)
    {
        var cohortExists = await _dbContext.Cohorts
            .AnyAsync(c => c.Id == cohortId, cancellationToken);

        if (!cohortExists)
        {
            return Result.Failure<IReadOnlyList<AdminSessionDto>>(
                Error.NotFound("Cohort.NotFound", $"Cohort with ID '{cohortId}' was not found."));
        }

        if (await EnsureCohortAccessIfScopedAsync(cohortId, cancellationToken) is { } denied)
        {
            return Result.Failure<IReadOnlyList<AdminSessionDto>>(denied.Error);
        }

        var sessions = await _dbContext.Sessions
            .AsNoTracking()
            .Where(s => s.CohortId == cohortId)
            .OrderBy(s => s.DisplayOrder)
            .ToListAsync(cancellationToken);

        var dtos = sessions.Select(SessionMapper.ToAdminDto).ToList();
        return Result.Success<IReadOnlyList<AdminSessionDto>>(dtos);
    }

    public async Task<Result<AdminSessionDto>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var session = await _dbContext.Sessions
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

        if (session is null)
        {
            return Result.Failure<AdminSessionDto>(
                Error.NotFound("Session.NotFound", $"Session with ID '{id}' was not found."));
        }

        if (await EnsureCohortAccessIfScopedAsync(session.CohortId, cancellationToken) is { } denied)
        {
            return Result.Failure<AdminSessionDto>(denied.Error);
        }

        return Result.Success(SessionMapper.ToAdminDto(session));
    }

    public async Task<Result<AdminSessionDto>> CreateAsync(
        Guid cohortId,
        string title,
        string? description,
        SessionType type,
        DateTimeOffset startsAt,
        DateTimeOffset endsAt,
        string? meetingLink,
        string? room,
        int? displayOrder,
        CancellationToken cancellationToken = default)
    {
        var cohort = await _dbContext.Cohorts
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == cohortId, cancellationToken);

        if (cohort is null)
        {
            return Result.Failure<AdminSessionDto>(
                Error.NotFound("Cohort.NotFound", $"Cohort with ID '{cohortId}' was not found."));
        }

        if (await EnsureCohortAccessIfScopedAsync(cohortId, cancellationToken) is { } denied)
        {
            return Result.Failure<AdminSessionDto>(denied.Error);
        }

        var ruleResult = SessionRules.ValidateSession(
            type,
            meetingLink,
            room,
            startsAt,
            endsAt,
            cohort.StartDate,
            cohort.EndDate);

        if (!ruleResult.IsSuccess)
        {
            return Result.Failure<AdminSessionDto>(ruleResult.Error);
        }

        int order;
        if (displayOrder.HasValue && displayOrder.Value > 0)
        {
            order = displayOrder.Value;
        }
        else
        {
            order = await _displayOrderReorderer.GetNextOrderAsync(
                _dbContext.Sessions.Where(s => s.CohortId == cohortId),
                cancellationToken);
        }

        var session = new Session
        {
            Id = Guid.NewGuid(),
            CohortId = cohortId,
            Title = title.Trim(),
            Description = description?.Trim(),
            Type = type,
            StartsAt = startsAt,
            EndsAt = endsAt,
            MeetingLink = type == SessionType.Live ? meetingLink?.Trim() : null,
            Room = type == SessionType.InPerson ? room?.Trim() : null,
            DisplayOrder = order,
            CreatedAt = _dateTimeProvider.UtcNow
        };

        _dbContext.Sessions.Add(session);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Created session {Id} in cohort {CohortId}", session.Id, cohortId);
        return Result.Success(SessionMapper.ToAdminDto(session));
    }

    public async Task<Result<AdminSessionDto>> UpdateAsync(
        Guid id,
        string title,
        string? description,
        SessionType type,
        DateTimeOffset startsAt,
        DateTimeOffset endsAt,
        string? meetingLink,
        string? room,
        int displayOrder,
        CancellationToken cancellationToken = default)
    {
        var session = await _dbContext.Sessions
            .Include(s => s.Cohort)
            .FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

        if (session is null)
        {
            return Result.Failure<AdminSessionDto>(
                Error.NotFound("Session.NotFound", $"Session with ID '{id}' was not found."));
        }

        if (await EnsureCohortAccessIfScopedAsync(session.CohortId, cancellationToken) is { } denied)
        {
            return Result.Failure<AdminSessionDto>(denied.Error);
        }

        if (session.Cohort is null)
        {
            return Result.Failure<AdminSessionDto>(
                Error.NotFound("Cohort.NotFound", "Parent cohort for session was not found."));
        }

        var ruleResult = SessionRules.ValidateSession(
            type,
            meetingLink,
            room,
            startsAt,
            endsAt,
            session.Cohort.StartDate,
            session.Cohort.EndDate);

        if (!ruleResult.IsSuccess)
        {
            return Result.Failure<AdminSessionDto>(ruleResult.Error);
        }

        session.Title = title.Trim();
        session.Description = description?.Trim();
        session.Type = type;
        session.StartsAt = startsAt;
        session.EndsAt = endsAt;
        session.MeetingLink = type == SessionType.Live ? meetingLink?.Trim() : null;
        session.Room = type == SessionType.InPerson ? room?.Trim() : null;
        session.DisplayOrder = displayOrder;
        session.UpdatedAt = _dateTimeProvider.UtcNow;

        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Updated session {Id}", session.Id);
        return Result.Success(SessionMapper.ToAdminDto(session));
    }

    public async Task<Result> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var session = await _dbContext.Sessions
            .FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

        if (session is null)
        {
            return Result.Failure(
                Error.NotFound("Session.NotFound", $"Session with ID '{id}' was not found."));
        }

        if (await EnsureCohortAccessIfScopedAsync(session.CohortId, cancellationToken) is { } denied)
        {
            return denied;
        }

        session.IsDeleted = true;
        session.DeletedAt = _dateTimeProvider.UtcNow;

        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Soft-deleted session {Id}", session.Id);
        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<AdminSessionDto>>> ReorderCohortSessionsAsync(
        Guid cohortId,
        IReadOnlyList<Guid> orderedIds,
        CancellationToken cancellationToken = default)
    {
        var cohortExists = await _dbContext.Cohorts
            .AnyAsync(c => c.Id == cohortId, cancellationToken);

        if (!cohortExists)
        {
            return Result.Failure<IReadOnlyList<AdminSessionDto>>(
                Error.NotFound("Cohort.NotFound", $"Cohort with ID '{cohortId}' was not found."));
        }

        if (await EnsureCohortAccessIfScopedAsync(cohortId, cancellationToken) is { } denied)
        {
            return Result.Failure<IReadOnlyList<AdminSessionDto>>(denied.Error);
        }

        var currentIds = await _dbContext.Sessions
            .Where(s => s.CohortId == cohortId)
            .Select(s => s.Id)
            .ToListAsync(cancellationToken);

        var ruleValidation = SessionRules.ValidateReorder(currentIds, orderedIds);
        if (!ruleValidation.IsSuccess)
        {
            return Result.Failure<IReadOnlyList<AdminSessionDto>>(ruleValidation.Error);
        }

        var reorderResult = await _displayOrderReorderer.ReorderAsync(
            _dbContext.Sessions.Where(s => s.CohortId == cohortId),
            orderedIds,
            cancellationToken);

        if (!reorderResult.IsSuccess)
        {
            return Result.Failure<IReadOnlyList<AdminSessionDto>>(reorderResult.Error);
        }

        var updatedSessions = await _dbContext.Sessions
            .AsNoTracking()
            .Where(s => s.CohortId == cohortId)
            .OrderBy(s => s.DisplayOrder)
            .ToListAsync(cancellationToken);

        var dtos = updatedSessions.Select(SessionMapper.ToAdminDto).ToList();
        return Result.Success<IReadOnlyList<AdminSessionDto>>(dtos);
    }
}

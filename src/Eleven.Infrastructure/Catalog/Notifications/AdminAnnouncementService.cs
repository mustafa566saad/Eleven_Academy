using Eleven.Application.Common.Interfaces;
using Eleven.Application.Notifications.DTOs;
using Eleven.Application.Notifications.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Domain.Notifications;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Notifications;

public sealed class AdminAnnouncementService(
    ElevenDbContext dbContext,
    IDateTimeProvider dateTimeProvider) : IAdminAnnouncementService
{
    public async Task<Result<PagedResult<AnnouncementResponse>>> GetAllAsync(
        AdminAnnouncementsQuery query,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        var baseQuery = dbContext.Announcements.AsNoTracking();

        if (query.IsPublished.HasValue)
        {
            baseQuery = baseQuery.Where(a => a.IsPublished == query.IsPublished.Value);
        }

        if (query.AudienceType.HasValue)
        {
            baseQuery = baseQuery.Where(a => a.AudienceType == query.AudienceType.Value);
        }

        var totalCount = await baseQuery.CountAsync(ct);

        var items = await baseQuery
            .OrderByDescending(a => a.CreatedAt)
            .ThenBy(a => a.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new AnnouncementResponse(
                a.Id,
                a.Title,
                a.Body,
                a.AudienceType,
                a.AudienceCohortId,
                a.AudienceRoleName,
                a.IsPublished,
                a.PublishedAt,
                a.CreatedAt,
                a.UpdatedAt))
            .ToListAsync(ct);

        return Result.Success(new PagedResult<AnnouncementResponse>(items, totalCount, page, pageSize));
    }

    public async Task<Result<AnnouncementResponse>> GetByIdAsync(
        Guid id,
        CancellationToken ct = default)
    {
        var item = await dbContext.Announcements
            .AsNoTracking()
            .Where(a => a.Id == id)
            .Select(a => new AnnouncementResponse(
                a.Id,
                a.Title,
                a.Body,
                a.AudienceType,
                a.AudienceCohortId,
                a.AudienceRoleName,
                a.IsPublished,
                a.PublishedAt,
                a.CreatedAt,
                a.UpdatedAt))
            .FirstOrDefaultAsync(ct);

        if (item is null)
        {
            return Result.Failure<AnnouncementResponse>(
                Error.NotFound(NotificationErrors.AnnouncementNotFound, $"Announcement '{id}' was not found."));
        }

        return Result.Success(item);
    }

    public async Task<Result<AnnouncementResponse>> CreateAsync(
        CreateAnnouncementRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var targetResult = await ResolveAudienceTargetAsync(
            request.AudienceType,
            request.AudienceCohortId,
            request.AudienceRoleName,
            ct);

        if (!targetResult.IsSuccess)
        {
            return Result.Failure<AnnouncementResponse>(targetResult.Error);
        }

        var announcement = new Announcement
        {
            Id = Guid.NewGuid(),
            Title = (request.Title ?? string.Empty).Trim(),
            Body = request.Body ?? string.Empty,
            AudienceType = request.AudienceType,
            AudienceCohortId = targetResult.Value.CohortId,
            AudienceRoleName = targetResult.Value.RoleName,
            IsPublished = false,
            PublishedAt = null
        };

        dbContext.Announcements.Add(announcement);
        await dbContext.SaveChangesAsync(ct);

        return Result.Success(ToDto(announcement));
    }

    public async Task<Result<AnnouncementResponse>> UpdateAsync(
        Guid id,
        UpdateAnnouncementRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var announcement = await dbContext.Announcements
            .FirstOrDefaultAsync(a => a.Id == id, ct);

        if (announcement is null)
        {
            return Result.Failure<AnnouncementResponse>(
                Error.NotFound(NotificationErrors.AnnouncementNotFound, $"Announcement '{id}' was not found."));
        }

        if (!AnnouncementRules.CanEdit(announcement.IsPublished))
        {
            return Result.Failure<AnnouncementResponse>(
                Error.Conflict(
                    NotificationErrors.AnnouncementAlreadyPublished,
                    "Published announcements cannot be edited."));
        }

        var targetResult = await ResolveAudienceTargetAsync(
            request.AudienceType,
            request.AudienceCohortId,
            request.AudienceRoleName,
            ct);

        if (!targetResult.IsSuccess)
        {
            return Result.Failure<AnnouncementResponse>(targetResult.Error);
        }

        announcement.Title = (request.Title ?? string.Empty).Trim();
        announcement.Body = request.Body ?? string.Empty;
        announcement.AudienceType = request.AudienceType;
        announcement.AudienceCohortId = targetResult.Value.CohortId;
        announcement.AudienceRoleName = targetResult.Value.RoleName;

        await dbContext.SaveChangesAsync(ct);

        return Result.Success(ToDto(announcement));
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var announcement = await dbContext.Announcements
            .FirstOrDefaultAsync(a => a.Id == id, ct);

        if (announcement is null)
        {
            return Result.Failure(
                Error.NotFound(NotificationErrors.AnnouncementNotFound, $"Announcement '{id}' was not found."));
        }

        announcement.IsDeleted = true;
        announcement.DeletedAt = dateTimeProvider.UtcNowOffset;

        await dbContext.SaveChangesAsync(ct);
        return Result.Success();
    }

    private async Task<Result<(Guid? CohortId, string? RoleName)>> ResolveAudienceTargetAsync(
        AnnouncementAudienceType type,
        Guid? cohortId,
        string? roleName,
        CancellationToken ct)
    {
        var audienceValidation = AnnouncementRules.ValidateAudience(type, cohortId, roleName);
        if (!audienceValidation.IsSuccess)
        {
            return Result.Failure<(Guid?, string?)>(audienceValidation.Error);
        }

        if (type == AnnouncementAudienceType.Cohort)
        {
            var cohortExists = await dbContext.Cohorts
                .AsNoTracking()
                .AnyAsync(c => c.Id == cohortId!.Value, ct);

            if (!cohortExists)
            {
                return Result.Failure<(Guid?, string?)>(
                    Error.NotFound(
                        NotificationErrors.AnnouncementTargetNotFound,
                        $"Target cohort '{cohortId}' was not found."));
            }

            return Result.Success<(Guid?, string?)>((cohortId, null));
        }

        if (type == AnnouncementAudienceType.Role)
        {
            var normalized = roleName!.Trim().ToUpperInvariant();
            var canonicalRoleName = await dbContext.Roles
                .AsNoTracking()
                .Where(r => r.NormalizedName == normalized)
                .Select(r => r.Name)
                .FirstOrDefaultAsync(ct);

            if (string.IsNullOrEmpty(canonicalRoleName))
            {
                return Result.Failure<(Guid?, string?)>(
                    Error.NotFound(
                        NotificationErrors.AnnouncementTargetNotFound,
                        $"Target role '{roleName.Trim()}' was not found."));
            }

            return Result.Success<(Guid?, string?)>((null, canonicalRoleName));
        }

        return Result.Success<(Guid?, string?)>((null, null));
    }

    private static AnnouncementResponse ToDto(Announcement a) =>
        new(
            a.Id,
            a.Title,
            a.Body,
            a.AudienceType,
            a.AudienceCohortId,
            a.AudienceRoleName,
            a.IsPublished,
            a.PublishedAt,
            a.CreatedAt,
            a.UpdatedAt);
}

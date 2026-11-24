using Eleven.Application.Common.Interfaces;
using Eleven.Application.Notifications.DTOs;
using Eleven.Application.Notifications.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Notifications;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Notifications;

public sealed class MeNotificationService(
    ElevenDbContext dbContext,
    ICurrentUserService currentUserService,
    IDateTimeProvider dateTimeProvider) : IMeNotificationService
{
    public async Task<Result<StudentNotificationsResponse>> GetMyNotificationsAsync(
        StudentNotificationsQuery query,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var userId = currentUserService.UserId;
        if (!userId.HasValue)
        {
            return Result.Failure<StudentNotificationsResponse>(
                Error.Unauthorized("Auth.Unauthorized", "User is not authenticated."));
        }

        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);
        var callerId = userId.Value;

        var unreadCount = await dbContext.Notifications
            .AsNoTracking()
            .CountAsync(n => n.UserId == callerId && !n.IsRead, ct);

        var baseQuery = dbContext.Notifications
            .AsNoTracking()
            .Where(n => n.UserId == callerId);

        if (query.IsRead.HasValue)
        {
            baseQuery = baseQuery.Where(n => n.IsRead == query.IsRead.Value);
        }

        var totalCount = await baseQuery.CountAsync(ct);

        var items = await baseQuery
            .OrderBy(n => n.IsRead)
            .ThenByDescending(n => n.CreatedAt)
            .ThenBy(n => n.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(n => new NotificationItemDto(
                n.Id,
                n.Title,
                n.Message,
                n.Type,
                n.RelatedEntityId,
                n.IsRead,
                n.ReadAt,
                n.CreatedAt))
            .ToListAsync(ct);

        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)pageSize);

        return Result.Success(new StudentNotificationsResponse(
            items,
            page,
            pageSize,
            totalCount,
            totalPages,
            unreadCount));
    }

    public async Task<Result> MarkAsReadAsync(Guid id, CancellationToken ct = default)
    {
        var userId = currentUserService.UserId;
        if (!userId.HasValue)
        {
            return Result.Failure(
                Error.Unauthorized("Auth.Unauthorized", "User is not authenticated."));
        }

        var notification = await dbContext.Notifications
            .FirstOrDefaultAsync(n => n.Id == id && n.UserId == userId.Value, ct);

        if (notification is null)
        {
            return Result.Failure(
                Error.NotFound(NotificationErrors.NotificationNotFound, $"Notification '{id}' was not found."));
        }

        if (!notification.IsRead)
        {
            notification.IsRead = true;
            notification.ReadAt = dateTimeProvider.UtcNowOffset;
            await dbContext.SaveChangesAsync(ct);
        }

        return Result.Success();
    }

    public async Task<Result> MarkAllAsReadAsync(CancellationToken ct = default)
    {
        var userId = currentUserService.UserId;
        if (!userId.HasValue)
        {
            return Result.Failure(
                Error.Unauthorized("Auth.Unauthorized", "User is not authenticated."));
        }

        var now = dateTimeProvider.UtcNowOffset;

        await dbContext.Notifications
            .Where(n => n.UserId == userId.Value && !n.IsRead)
            .ExecuteUpdateAsync(s => s
                .SetProperty(n => n.IsRead, true)
                .SetProperty(n => n.ReadAt, now),
                ct);

        return Result.Success();
    }
}

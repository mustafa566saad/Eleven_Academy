using Eleven.Domain.Notifications;

namespace Eleven.Application.Notifications.DTOs;

public sealed record StudentNotificationsQuery(
    bool? IsRead = null,
    int Page = 1,
    int PageSize = 20);

public sealed record NotificationItemDto(
    Guid Id,
    string Title,
    string Message,
    NotificationType Type,
    Guid? RelatedEntityId,
    bool IsRead,
    DateTimeOffset? ReadAt,
    DateTimeOffset CreatedAt);

public sealed record StudentNotificationsResponse(
    IReadOnlyList<NotificationItemDto> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages,
    int UnreadCount);

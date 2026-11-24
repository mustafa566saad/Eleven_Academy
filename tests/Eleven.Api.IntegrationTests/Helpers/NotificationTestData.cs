using Eleven.Domain.Entities;
using Eleven.Domain.Notifications;
using Eleven.Infrastructure.Persistence;

namespace Eleven.Api.IntegrationTests.Helpers;

public static class NotificationTestData
{
    public static async Task<Announcement> SeedAnnouncementAsync(
        ElevenDbContext db,
        string title = "Test Announcement",
        string body = "Announcement body",
        AnnouncementAudienceType audienceType = AnnouncementAudienceType.All,
        Guid? audienceCohortId = null,
        string? audienceRoleName = null,
        bool isPublished = false,
        DateTimeOffset? publishedAt = null,
        CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var announcement = new Announcement
        {
            Id = Guid.NewGuid(),
            Title = title,
            Body = body,
            AudienceType = audienceType,
            AudienceCohortId = audienceCohortId,
            AudienceRoleName = audienceRoleName,
            IsPublished = isPublished,
            PublishedAt = isPublished ? (publishedAt ?? now) : null,
            CreatedAt = now
        };

        db.Announcements.Add(announcement);
        await db.SaveChangesAsync(ct);
        return announcement;
    }

    public static async Task<Notification> SeedNotificationAsync(
        ElevenDbContext db,
        Guid userId,
        string title = "Test Notification",
        string message = "Notification message",
        NotificationType type = NotificationType.AnnouncementPublished,
        Guid? relatedEntityId = null,
        bool isRead = false,
        DateTimeOffset? readAt = null,
        DateTimeOffset? createdAt = null,
        CancellationToken ct = default)
    {
        var now = createdAt ?? DateTimeOffset.UtcNow;
        var notification = new Notification
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Title = title,
            Message = message,
            Type = type,
            RelatedEntityId = relatedEntityId,
            IsRead = isRead,
            ReadAt = isRead ? (readAt ?? now) : null,
            CreatedAt = now
        };

        db.Notifications.Add(notification);
        await db.SaveChangesAsync(ct);
        return notification;
    }
}

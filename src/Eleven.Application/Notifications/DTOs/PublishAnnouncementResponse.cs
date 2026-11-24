namespace Eleven.Application.Notifications.DTOs;

public sealed record PublishAnnouncementResponse(
    AnnouncementResponse Announcement,
    int RecipientsCount);

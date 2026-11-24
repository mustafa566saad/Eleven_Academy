using Eleven.Domain.Notifications;

namespace Eleven.Application.Notifications.Interfaces;

public sealed record NotificationRecipient(Guid UserId, string? Email);

public interface INotificationSender
{
    Task SendAsync(
        IReadOnlyList<NotificationRecipient> recipients,
        NotificationType type,
        NotificationContent content,
        Guid? relatedEntityId,
        bool sendEmail = true,
        CancellationToken ct = default);
}

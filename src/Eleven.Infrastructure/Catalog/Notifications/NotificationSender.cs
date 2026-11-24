using Eleven.Application.Common.Interfaces;
using Eleven.Application.Notifications.Interfaces;
using Eleven.Domain.Entities;
using Eleven.Domain.Notifications;
using Eleven.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;

namespace Eleven.Infrastructure.Catalog.Notifications;

public sealed class NotificationSender(
    ElevenDbContext dbContext,
    IEmailService emailService,
    IDateTimeProvider dateTimeProvider,
    ILogger<NotificationSender> logger) : Eleven.Application.Notifications.Interfaces.INotificationSender
{
    public async Task SendAsync(
        IReadOnlyList<NotificationRecipient> recipients,
        NotificationType type,
        NotificationContent content,
        Guid? relatedEntityId,
        bool sendEmail = true,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(recipients);
        ArgumentNullException.ThrowIfNull(content);

        if (recipients.Count == 0)
        {
            return;
        }

        var distinctRecipients = recipients
            .Where(r => r.UserId != Guid.Empty)
            .GroupBy(r => r.UserId)
            .Select(g => g.FirstOrDefault(r => !string.IsNullOrWhiteSpace(r.Email)) ?? g.First())
            .ToList();

        if (distinctRecipients.Count == 0)
        {
            return;
        }

        var now = dateTimeProvider.UtcNowOffset;
        var pairs = distinctRecipients
            .Select(r => (
                Recipient: r,
                Notification: new Notification
                {
                    Id = Guid.NewGuid(),
                    UserId = r.UserId,
                    Title = content.Title,
                    Message = content.Message,
                    Type = type,
                    RelatedEntityId = relatedEntityId,
                    IsRead = false,
                    ReadAt = null,
                    CreatedAt = now
                }))
            .ToList();

        dbContext.Notifications.AddRange(pairs.Select(p => p.Notification));
        await dbContext.SaveChangesAsync(ct);

        if (!sendEmail)
        {
            return;
        }

        foreach (var (recipient, notification) in pairs)
        {
            if (string.IsNullOrWhiteSpace(recipient.Email))
            {
                continue;
            }

            try
            {
                await emailService.SendEmailAsync(
                    recipient.Email,
                    content.EmailSubject,
                    content.EmailHtmlBody,
                    isHtml: true,
                    ct);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    ex,
                    "Email delivery failed for user {UserId}, notification {NotificationId}, type {NotificationType}.",
                    recipient.UserId,
                    notification.Id,
                    type);
            }
        }
    }
}

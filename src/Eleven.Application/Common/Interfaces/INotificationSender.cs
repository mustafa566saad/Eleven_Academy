namespace Eleven.Application.Common.Interfaces;

public sealed record NotificationMessage(
    Guid UserId,
    string Title,
    string Body,
    string Type,
    Guid? ReferenceId = null,
    string? ReferenceType = null);

public interface INotificationSender
{
    Task SendAsync(NotificationMessage message, CancellationToken cancellationToken = default);
}


using Eleven.Application.Notifications.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Notifications.Interfaces;

public interface IMeNotificationService
{
    Task<Result<StudentNotificationsResponse>> GetMyNotificationsAsync(
        StudentNotificationsQuery query,
        CancellationToken ct = default);

    Task<Result> MarkAsReadAsync(
        Guid id,
        CancellationToken ct = default);

    Task<Result> MarkAllAsReadAsync(
        CancellationToken ct = default);
}

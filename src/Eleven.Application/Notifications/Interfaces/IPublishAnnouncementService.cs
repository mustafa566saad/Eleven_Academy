using Eleven.Application.Notifications.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Notifications.Interfaces;

public interface IPublishAnnouncementService
{
    Task<Result<PublishAnnouncementResponse>> PublishAsync(
        Guid id,
        CancellationToken ct = default);
}

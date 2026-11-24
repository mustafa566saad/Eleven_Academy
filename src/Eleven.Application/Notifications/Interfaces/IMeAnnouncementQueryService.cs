using Eleven.Application.Notifications.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Notifications.Interfaces;

public interface IMeAnnouncementQueryService
{
    Task<Result<PagedResult<StudentAnnouncementItemDto>>> GetMyAnnouncementsAsync(
        StudentAnnouncementsQuery query,
        CancellationToken ct = default);
}

using Eleven.Application.Notifications.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Notifications.Interfaces;

public interface IAdminAnnouncementService
{
    Task<Result<PagedResult<AnnouncementResponse>>> GetAllAsync(
        AdminAnnouncementsQuery query,
        CancellationToken ct = default);

    Task<Result<AnnouncementResponse>> GetByIdAsync(
        Guid id,
        CancellationToken ct = default);

    Task<Result<AnnouncementResponse>> CreateAsync(
        CreateAnnouncementRequest request,
        CancellationToken ct = default);

    Task<Result<AnnouncementResponse>> UpdateAsync(
        Guid id,
        UpdateAnnouncementRequest request,
        CancellationToken ct = default);

    Task<Result> DeleteAsync(
        Guid id,
        CancellationToken ct = default);
}

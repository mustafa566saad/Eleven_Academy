using Eleven.Application.Reports.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Reports.Interfaces;

public interface IAdminDashboardService
{
    Task<Result<AdminDashboardResponse>> GetDashboardAsync(CancellationToken cancellationToken = default);
}

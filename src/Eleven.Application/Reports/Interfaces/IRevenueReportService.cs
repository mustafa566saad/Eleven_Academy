using Eleven.Application.Reports.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Reports.Interfaces;

public interface IRevenueReportService
{
    Task<Result<RevenueReportResponse>> GetRevenueReportAsync(
        RevenueReportQuery query,
        CancellationToken cancellationToken = default);
}

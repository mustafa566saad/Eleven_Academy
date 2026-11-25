using Eleven.Application.Reports.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Reports.Interfaces;

public interface IOverdueReportService
{
    Task<Result<OverdueReportResponse>> GetOverdueReportAsync(
        OverdueReportQuery query,
        CancellationToken cancellationToken = default);
}

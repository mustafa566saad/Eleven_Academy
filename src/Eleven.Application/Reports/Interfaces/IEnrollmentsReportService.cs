using Eleven.Application.Reports.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Reports.Interfaces;

public interface IEnrollmentsReportService
{
    Task<Result<EnrollmentsReportResponse>> GetEnrollmentsReportAsync(
        EnrollmentsReportQuery query,
        CancellationToken cancellationToken = default);
}

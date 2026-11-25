using Eleven.Application.Reports.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Reports.Interfaces;

public interface IAttendanceReportService
{
    Task<Result<AttendanceReportResponse>> GetAttendanceReportAsync(
        AttendanceReportQuery query,
        CancellationToken cancellationToken = default);
}

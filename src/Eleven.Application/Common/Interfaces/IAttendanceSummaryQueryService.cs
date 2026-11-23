using Eleven.Application.Attendance.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

public interface IAttendanceSummaryQueryService
{
    Task<Result<CohortAttendanceSummaryDto>> GetSummaryAsync(
        Guid cohortId,
        DateTimeOffset? from = null,
        DateTimeOffset? to = null,
        int page = 1,
        int pageSize = 20,
        string? sort = null,
        CancellationToken ct = default);
}

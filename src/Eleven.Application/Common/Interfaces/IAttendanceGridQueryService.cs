using Eleven.Application.Attendance.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

public interface IAttendanceGridQueryService
{
    Task<Result<CohortAttendanceGridDto>> GetGridAsync(
        Guid cohortId,
        int page = 1,
        int pageSize = 20,
        DateTimeOffset? from = null,
        DateTimeOffset? to = null,
        CancellationToken ct = default);
}

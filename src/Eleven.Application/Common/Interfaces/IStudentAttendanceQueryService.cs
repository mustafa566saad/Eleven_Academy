using Eleven.Application.Attendance.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

public interface IStudentAttendanceQueryService
{
    Task<Result<StudentCohortAttendanceDto>> GetMyAttendanceAsync(
        Guid cohortId,
        DateTimeOffset? from = null,
        DateTimeOffset? to = null,
        CancellationToken ct = default);
}

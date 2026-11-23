using Eleven.Application.Attendance.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

public interface IAttendanceRosterService
{
    Task<Result<SessionRosterDto>> GetRosterAsync(Guid sessionId, CancellationToken ct = default);

    Task<IReadOnlyList<Guid>> GetRosterIdsAsync(Guid cohortId, CancellationToken ct = default);
}

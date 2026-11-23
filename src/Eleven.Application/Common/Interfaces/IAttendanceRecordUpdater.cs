using Eleven.Application.Attendance.DTOs;
using Eleven.Application.Attendance.Update;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

public interface IAttendanceRecordUpdater
{
    Task<Result<AttendanceRecordDto>> UpdateAsync(
        Guid recordId,
        UpdateAttendanceRequest request,
        UpdateMode mode,
        CancellationToken ct = default);
}

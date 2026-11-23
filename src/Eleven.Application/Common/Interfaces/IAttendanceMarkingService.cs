using Eleven.Application.Attendance.DTOs;
using Eleven.Application.Attendance.Mark;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

public interface IAttendanceMarkingService
{
    Task<Result<BulkMarkAttendanceResultDto>> BulkMarkAsync(
        Guid sessionId,
        IReadOnlyList<BulkAttendanceEntryRequest> entries,
        CancellationToken ct = default);
}

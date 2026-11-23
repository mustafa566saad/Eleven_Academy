using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Attendance;

public sealed class SessionHasAttendanceGuard(ElevenDbContext dbContext) : IDeletionGuard<Session>
{
    public async Task<Result> CanDeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var hasAttendance = await dbContext.AttendanceRecords
            .AnyAsync(r => r.SessionId == id, cancellationToken);

        if (hasAttendance)
        {
            return Result.Failure(
                Error.Conflict(
                    "Session.HasAttendance",
                    $"Cannot delete session with ID '{id}' because it has attendance records."));
        }

        return Result.Success();
    }
}

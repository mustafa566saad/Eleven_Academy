using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog;

public class SessionHasRecordingsGuard : IDeletionGuard<Session>
{
    private readonly ElevenDbContext _dbContext;

    public SessionHasRecordingsGuard(ElevenDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    public async Task<Result> CanDeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var hasRecordings = await _dbContext.Recordings
            .AnyAsync(r => r.SessionId == id, cancellationToken);

        if (hasRecordings)
        {
            return Result.Failure(
                Error.Conflict("Session.HasRecordings", $"Cannot delete session with ID '{id}' because it has recordings."));
        }

        return Result.Success();
    }
}

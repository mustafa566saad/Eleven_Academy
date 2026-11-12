using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Sessions.Commands;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;

namespace Eleven.Infrastructure.Catalog;

public class GuardedDeleteSessionCommandHandler : ICommandHandler<DeleteSessionCommand, bool>
{
    private readonly IEnumerable<IDeletionGuard<Session>> _guards;
    private readonly ISessionService _sessionService;

    public GuardedDeleteSessionCommandHandler(
        IEnumerable<IDeletionGuard<Session>> guards,
        ISessionService sessionService)
    {
        _guards = guards ?? throw new ArgumentNullException(nameof(guards));
        _sessionService = sessionService ?? throw new ArgumentNullException(nameof(sessionService));
    }

    public async Task<Result<bool>> HandleAsync(
        DeleteSessionCommand command,
        CancellationToken cancellationToken = default)
    {
        foreach (var guard in _guards)
        {
            var canDelete = await guard.CanDeleteAsync(command.Id, cancellationToken);
            if (!canDelete.IsSuccess)
            {
                return Result<bool>.Failure(canDelete.Error);
            }
        }

        var result = await _sessionService.DeleteAsync(command.Id, cancellationToken);
        if (!result.IsSuccess)
        {
            return Result<bool>.Failure(result.Error);
        }

        return Result<bool>.Success(true);
    }
}

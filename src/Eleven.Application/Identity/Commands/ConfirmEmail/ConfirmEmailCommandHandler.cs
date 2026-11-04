using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;

namespace Eleven.Application.Identity.Commands.ConfirmEmail;

public class ConfirmEmailCommandHandler : ICommandHandler<ConfirmEmailCommand, string>
{
    private readonly IIdentityService _identityService;

    public ConfirmEmailCommandHandler(IIdentityService identityService)
    {
        _identityService = identityService;
    }

    public Task<Result<string>> HandleAsync(ConfirmEmailCommand command, CancellationToken cancellationToken = default)
    {
        return _identityService.ConfirmEmailAsync(command.UserId, command.Token, cancellationToken);
    }
}


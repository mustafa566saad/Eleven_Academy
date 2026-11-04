using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;

namespace Eleven.Application.Identity.Commands.ResendConfirmation;

public class ResendConfirmationCommandHandler : ICommandHandler<ResendConfirmationCommand, string>
{
    private readonly IIdentityService _identityService;

    public ResendConfirmationCommandHandler(IIdentityService identityService)
    {
        _identityService = identityService;
    }

    public Task<Result<string>> HandleAsync(ResendConfirmationCommand command, CancellationToken cancellationToken = default)
    {
        return _identityService.ResendConfirmationEmailAsync(command.Email, cancellationToken);
    }
}


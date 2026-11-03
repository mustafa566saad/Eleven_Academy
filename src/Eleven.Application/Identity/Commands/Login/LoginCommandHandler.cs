using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Identity.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Identity.Commands.Login;

public class LoginCommandHandler : ICommandHandler<LoginCommand, AuthResponseDto>
{
    private readonly IIdentityService _identityService;

    public LoginCommandHandler(IIdentityService identityService)
    {
        _identityService = identityService;
    }

    public Task<Result<AuthResponseDto>> HandleAsync(LoginCommand command, CancellationToken cancellationToken = default)
    {
        return _identityService.LoginAsync(
            command.Email,
            command.Password,
            command.IpAddress,
            cancellationToken);
    }
}


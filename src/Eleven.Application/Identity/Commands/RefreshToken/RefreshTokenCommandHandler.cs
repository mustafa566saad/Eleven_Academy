using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Identity.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Identity.Commands.RefreshToken;

public class RefreshTokenCommandHandler : ICommandHandler<RefreshTokenCommand, AuthResponseDto>
{
    private readonly IIdentityService _identityService;

    public RefreshTokenCommandHandler(IIdentityService identityService)
    {
        _identityService = identityService;
    }

    public Task<Result<AuthResponseDto>> HandleAsync(RefreshTokenCommand command, CancellationToken cancellationToken = default)
    {
        return _identityService.RefreshTokenAsync(
            command.RefreshToken,
            command.IpAddress,
            cancellationToken);
    }
}


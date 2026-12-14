using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Identity.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Identity.Commands.GoogleLogin;

public class GoogleLoginCommandHandler : ICommandHandler<GoogleLoginCommand, AuthResponseDto>
{
    private readonly IIdentityService _identityService;

    public GoogleLoginCommandHandler(IIdentityService identityService)
    {
        _identityService = identityService;
    }

    public Task<Result<AuthResponseDto>> HandleAsync(
        GoogleLoginCommand command,
        CancellationToken cancellationToken = default)
    {
        return _identityService.GoogleLoginAsync(
            command.IdToken,
            command.IpAddress,
            cancellationToken);
    }
}

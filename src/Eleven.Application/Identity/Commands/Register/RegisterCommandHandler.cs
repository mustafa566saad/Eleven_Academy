using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Identity.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Identity.Commands.Register;

public class RegisterCommandHandler : ICommandHandler<RegisterCommand, AuthResponseDto>
{
    private readonly IIdentityService _identityService;

    public RegisterCommandHandler(IIdentityService _identityService)
    {
        this._identityService = _identityService;
    }

    public Task<Result<AuthResponseDto>> HandleAsync(RegisterCommand command, CancellationToken cancellationToken = default)
    {
        return _identityService.RegisterAsync(
            command.Email,
            command.Password,
            command.FirstName,
            command.LastName,
            command.GuardianName,
            command.GuardianPhone,
            command.IpAddress,
            cancellationToken);
    }
}

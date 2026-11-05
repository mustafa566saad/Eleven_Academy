using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;

namespace Eleven.Application.Identity.Commands.ResetPassword;

public class ResetPasswordCommandHandler : ICommandHandler<ResetPasswordCommand, string>
{
    private readonly IIdentityService _identityService;

    public ResetPasswordCommandHandler(IIdentityService identityService)
    {
        _identityService = identityService;
    }

    public Task<Result<string>> HandleAsync(ResetPasswordCommand command, CancellationToken cancellationToken = default)
    {
        return _identityService.ResetPasswordAsync(
            command.Email,
            command.Token,
            command.NewPassword,
            cancellationToken);
    }
}


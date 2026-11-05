using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;

namespace Eleven.Application.Admin.Users.Commands;

public record DeleteAdminUserCommand(Guid UserId) : ICommand<bool>;

public class DeleteAdminUserCommandHandler : ICommandHandler<DeleteAdminUserCommand, bool>
{
    private readonly IAdminUserService _adminUserService;

    public DeleteAdminUserCommandHandler(IAdminUserService adminUserService)
    {
        _adminUserService = adminUserService;
    }

    public async Task<Result<bool>> HandleAsync(DeleteAdminUserCommand command, CancellationToken cancellationToken = default)
    {
        var result = await _adminUserService.DeleteUserAsync(command.UserId, cancellationToken);
        if (!result.IsSuccess)
        {
            return Result<bool>.Failure(result.Error);
        }

        return Result<bool>.Success(true);
    }
}

public record ToggleUserStatusCommand(Guid UserId, bool IsActive) : ICommand<bool>;

public class ToggleUserStatusCommandHandler : ICommandHandler<ToggleUserStatusCommand, bool>
{
    private readonly IAdminUserService _adminUserService;

    public ToggleUserStatusCommandHandler(IAdminUserService adminUserService)
    {
        _adminUserService = adminUserService;
    }

    public async Task<Result<bool>> HandleAsync(ToggleUserStatusCommand command, CancellationToken cancellationToken = default)
    {
        var result = await _adminUserService.ToggleUserStatusAsync(command.UserId, command.IsActive, cancellationToken);
        if (!result.IsSuccess)
        {
            return Result<bool>.Failure(result.Error);
        }

        return Result<bool>.Success(true);
    }
}

public record UpdateUserRolesCommand(Guid UserId, IReadOnlyList<string> Roles) : ICommand<bool>;

public class UpdateUserRolesCommandHandler : ICommandHandler<UpdateUserRolesCommand, bool>
{
    private readonly IAdminUserService _adminUserService;

    public UpdateUserRolesCommandHandler(IAdminUserService adminUserService)
    {
        _adminUserService = adminUserService;
    }

    public async Task<Result<bool>> HandleAsync(UpdateUserRolesCommand command, CancellationToken cancellationToken = default)
    {
        var result = await _adminUserService.UpdateUserRolesAsync(command.UserId, command.Roles, cancellationToken);
        if (!result.IsSuccess)
        {
            return Result<bool>.Failure(result.Error);
        }

        return Result<bool>.Success(true);
    }
}


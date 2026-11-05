using Eleven.Application.Admin.DTOs;
using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Admin.Roles.Commands;

public record CreateRoleCommand(
    string Name,
    string? Description,
    IReadOnlyList<string> Permissions) : ICommand<RoleDto>;

public class CreateRoleCommandValidator : AbstractValidator<CreateRoleCommand>
{
    public CreateRoleCommandValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Role name is required.")
            .MaximumLength(100);

        RuleFor(x => x.Description)
            .MaximumLength(500);

        RuleFor(x => x.Permissions)
            .NotNull().WithMessage("Permissions list cannot be null.");
    }
}

public class CreateRoleCommandHandler : ICommandHandler<CreateRoleCommand, RoleDto>
{
    private readonly IAdminRoleService _adminRoleService;

    public CreateRoleCommandHandler(IAdminRoleService adminRoleService)
    {
        _adminRoleService = adminRoleService;
    }

    public Task<Result<RoleDto>> HandleAsync(CreateRoleCommand command, CancellationToken cancellationToken = default)
    {
        return _adminRoleService.CreateRoleAsync(
            command.Name,
            command.Description,
            command.Permissions,
            cancellationToken);
    }
}

public record UpdateRoleCommand(
    Guid RoleId,
    string? Description,
    IReadOnlyList<string> Permissions) : ICommand<RoleDto>;

public class UpdateRoleCommandValidator : AbstractValidator<UpdateRoleCommand>
{
    public UpdateRoleCommandValidator()
    {
        RuleFor(x => x.RoleId)
            .NotEmpty().WithMessage("Role ID is required.");

        RuleFor(x => x.Description)
            .MaximumLength(500);

        RuleFor(x => x.Permissions)
            .NotNull().WithMessage("Permissions list cannot be null.");
    }
}

public class UpdateRoleCommandHandler : ICommandHandler<UpdateRoleCommand, RoleDto>
{
    private readonly IAdminRoleService _adminRoleService;

    public UpdateRoleCommandHandler(IAdminRoleService adminRoleService)
    {
        _adminRoleService = adminRoleService;
    }

    public Task<Result<RoleDto>> HandleAsync(UpdateRoleCommand command, CancellationToken cancellationToken = default)
    {
        return _adminRoleService.UpdateRoleAsync(
            command.RoleId,
            command.Description,
            command.Permissions,
            cancellationToken);
    }
}

public record DeleteRoleCommand(Guid RoleId) : ICommand<bool>;

public class DeleteRoleCommandHandler : ICommandHandler<DeleteRoleCommand, bool>
{
    private readonly IAdminRoleService _adminRoleService;

    public DeleteRoleCommandHandler(IAdminRoleService adminRoleService)
    {
        _adminRoleService = adminRoleService;
    }

    public async Task<Result<bool>> HandleAsync(DeleteRoleCommand command, CancellationToken cancellationToken = default)
    {
        var result = await _adminRoleService.DeleteRoleAsync(command.RoleId, cancellationToken);
        if (!result.IsSuccess)
        {
            return Result<bool>.Failure(result.Error);
        }

        return Result<bool>.Success(true);
    }
}


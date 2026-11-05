using Eleven.Application.Admin.DTOs;
using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Admin.Users.Commands;

public record UpdateAdminUserCommand(
    Guid UserId,
    string FirstName,
    string LastName,
    string? Phone) : ICommand<AdminUserDetailDto>;

public class UpdateAdminUserCommandValidator : AbstractValidator<UpdateAdminUserCommand>
{
    public UpdateAdminUserCommandValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty().WithMessage("User ID is required.");

        RuleFor(x => x.FirstName)
            .NotEmpty().WithMessage("First name is required.")
            .MaximumLength(100);

        RuleFor(x => x.LastName)
            .NotEmpty().WithMessage("Last name is required.")
            .MaximumLength(100);

        RuleFor(x => x.Phone)
            .MaximumLength(50);
    }
}

public class UpdateAdminUserCommandHandler : ICommandHandler<UpdateAdminUserCommand, AdminUserDetailDto>
{
    private readonly IAdminUserService _adminUserService;

    public UpdateAdminUserCommandHandler(IAdminUserService adminUserService)
    {
        _adminUserService = adminUserService;
    }

    public Task<Result<AdminUserDetailDto>> HandleAsync(UpdateAdminUserCommand command, CancellationToken cancellationToken = default)
    {
        return _adminUserService.UpdateUserAsync(
            command.UserId,
            command.FirstName,
            command.LastName,
            command.Phone,
            cancellationToken);
    }
}


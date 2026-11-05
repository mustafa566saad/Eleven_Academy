using Eleven.Application.Admin.DTOs;
using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Admin.Users.Commands;

public record CreateAdminUserCommand(
    string Email,
    string Password,
    string FirstName,
    string LastName,
    string? Phone,
    IReadOnlyList<string> Roles) : ICommand<AdminUserDetailDto>;

public class CreateAdminUserCommandValidator : AbstractValidator<CreateAdminUserCommand>
{
    public CreateAdminUserCommandValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty().WithMessage("Email is required.")
            .EmailAddress().WithMessage("A valid email address is required.");

        RuleFor(x => x.Password)
            .NotEmpty().WithMessage("Password is required.")
            .MinimumLength(8).WithMessage("Password must be at least 8 characters long.")
            .Matches(@"[A-Z]").WithMessage("Password must contain at least one uppercase letter.")
            .Matches(@"[a-z]").WithMessage("Password must contain at least one lowercase letter.")
            .Matches(@"[0-9]").WithMessage("Password must contain at least one digit.");

        RuleFor(x => x.FirstName)
            .NotEmpty().WithMessage("First name is required.")
            .MaximumLength(100);

        RuleFor(x => x.LastName)
            .NotEmpty().WithMessage("Last name is required.")
            .MaximumLength(100);

        RuleFor(x => x.Phone)
            .MaximumLength(50);

        RuleFor(x => x.Roles)
            .NotEmpty().WithMessage("At least one role must be assigned.");
    }
}

public class CreateAdminUserCommandHandler : ICommandHandler<CreateAdminUserCommand, AdminUserDetailDto>
{
    private readonly IAdminUserService _adminUserService;

    public CreateAdminUserCommandHandler(IAdminUserService adminUserService)
    {
        _adminUserService = adminUserService;
    }

    public Task<Result<AdminUserDetailDto>> HandleAsync(CreateAdminUserCommand command, CancellationToken cancellationToken = default)
    {
        return _adminUserService.CreateUserAsync(
            command.Email,
            command.Password,
            command.FirstName,
            command.LastName,
            command.Phone,
            command.Roles,
            cancellationToken);
    }
}


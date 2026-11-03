using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Identity.DTOs;

namespace Eleven.Application.Identity.Commands.Register;

public record RegisterCommand(
    string Email,
    string Password,
    string FirstName,
    string LastName,
    string? Phone = null,
    string? IpAddress = null) : ICommand<AuthResponseDto>;

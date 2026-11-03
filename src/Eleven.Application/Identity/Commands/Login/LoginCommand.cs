using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Identity.DTOs;

namespace Eleven.Application.Identity.Commands.Login;

public record LoginCommand(
    string Email,
    string Password,
    string? IpAddress = null) : ICommand<AuthResponseDto>;


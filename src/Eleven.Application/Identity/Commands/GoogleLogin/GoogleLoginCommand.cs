using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Identity.DTOs;

namespace Eleven.Application.Identity.Commands.GoogleLogin;

public record GoogleLoginCommand(
    string IdToken,
    string? IpAddress = null) : ICommand<AuthResponseDto>;

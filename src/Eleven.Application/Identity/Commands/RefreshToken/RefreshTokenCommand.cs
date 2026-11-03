using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Identity.DTOs;

namespace Eleven.Application.Identity.Commands.RefreshToken;

public record RefreshTokenCommand(
    string RefreshToken,
    string? IpAddress = null) : ICommand<AuthResponseDto>;


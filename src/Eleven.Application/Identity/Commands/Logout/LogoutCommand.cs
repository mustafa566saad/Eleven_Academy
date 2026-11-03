using Eleven.Application.Common.Dispatcher;

namespace Eleven.Application.Identity.Commands.Logout;

public record LogoutCommand(
    string RefreshToken,
    string? IpAddress = null) : ICommand<bool>;


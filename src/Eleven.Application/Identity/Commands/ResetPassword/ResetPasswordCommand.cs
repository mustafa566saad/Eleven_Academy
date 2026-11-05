using Eleven.Application.Common.Dispatcher;

namespace Eleven.Application.Identity.Commands.ResetPassword;

public record ResetPasswordCommand(
    string Email,
    string Token,
    string NewPassword,
    string ConfirmPassword) : ICommand<string>;


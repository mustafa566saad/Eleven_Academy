using Eleven.Application.Common.Dispatcher;

namespace Eleven.Application.Identity.Commands.ForgotPassword;

public record ForgotPasswordCommand(
    string Email) : ICommand<string>;


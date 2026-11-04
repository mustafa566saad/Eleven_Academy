using Eleven.Application.Common.Dispatcher;

namespace Eleven.Application.Identity.Commands.ResendConfirmation;

public record ResendConfirmationCommand(
    string Email) : ICommand<string>;


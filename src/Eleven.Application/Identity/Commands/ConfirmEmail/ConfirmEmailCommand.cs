using Eleven.Application.Common.Dispatcher;

namespace Eleven.Application.Identity.Commands.ConfirmEmail;

public record ConfirmEmailCommand(
    Guid UserId,
    string Token) : ICommand<string>;


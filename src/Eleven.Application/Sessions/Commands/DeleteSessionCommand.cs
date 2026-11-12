using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Sessions.Commands;

public record DeleteSessionCommand(Guid Id) : ICommand<bool>;

public class DeleteSessionCommandValidator : AbstractValidator<DeleteSessionCommand>
{
    public DeleteSessionCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Session ID is required.");
    }
}

public class DeleteSessionCommandHandler : ICommandHandler<DeleteSessionCommand, bool>
{
    private readonly ISessionService _sessionService;

    public DeleteSessionCommandHandler(ISessionService sessionService)
    {
        _sessionService = sessionService;
    }

    public async Task<Result<bool>> HandleAsync(DeleteSessionCommand command, CancellationToken cancellationToken = default)
    {
        var result = await _sessionService.DeleteAsync(command.Id, cancellationToken);
        if (!result.IsSuccess)
        {
            return Result<bool>.Failure(result.Error);
        }

        return Result<bool>.Success(true);
    }
}

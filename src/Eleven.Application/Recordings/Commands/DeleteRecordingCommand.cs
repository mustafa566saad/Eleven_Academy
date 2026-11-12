using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Recordings.Commands;

public record DeleteRecordingCommand(Guid Id) : ICommand<bool>;

public class DeleteRecordingCommandValidator : AbstractValidator<DeleteRecordingCommand>
{
    public DeleteRecordingCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Recording ID is required.");
    }
}

public class DeleteRecordingCommandHandler : ICommandHandler<DeleteRecordingCommand, bool>
{
    private readonly IRecordingService _recordingService;

    public DeleteRecordingCommandHandler(IRecordingService recordingService)
    {
        _recordingService = recordingService;
    }

    public async Task<Result<bool>> HandleAsync(
        DeleteRecordingCommand command,
        CancellationToken cancellationToken = default)
    {
        var result = await _recordingService.DeleteAsync(command.Id, cancellationToken);
        if (!result.IsSuccess)
        {
            return Result<bool>.Failure(result.Error);
        }

        return Result<bool>.Success(true);
    }
}

using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Assignments.Commands;

public sealed record DeleteAssignmentCommand(Guid Id) : ICommand<bool>;

public class DeleteAssignmentCommandValidator : AbstractValidator<DeleteAssignmentCommand>
{
    public DeleteAssignmentCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Assignment ID is required.");
    }
}

public class DeleteAssignmentCommandHandler(IAssignmentService assignmentService)
    : ICommandHandler<DeleteAssignmentCommand, bool>
{
    public async Task<Result<bool>> HandleAsync(
        DeleteAssignmentCommand command,
        CancellationToken cancellationToken = default)
    {
        var result = await assignmentService.DeleteAsync(command.Id, cancellationToken);
        return result.IsSuccess
            ? Result.Success(true)
            : Result.Failure<bool>(result.Error);
    }
}

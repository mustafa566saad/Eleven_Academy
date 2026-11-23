using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Assignments.Commands;

public sealed record DeleteAssignmentAttachmentCommand(
    Guid AssignmentId,
    Guid AttachmentId) : ICommand<bool>;

public class DeleteAssignmentAttachmentCommandValidator : AbstractValidator<DeleteAssignmentAttachmentCommand>
{
    public DeleteAssignmentAttachmentCommandValidator()
    {
        RuleFor(x => x.AssignmentId)
            .NotEmpty().WithMessage("Assignment ID is required.");

        RuleFor(x => x.AttachmentId)
            .NotEmpty().WithMessage("Attachment ID is required.");
    }
}

public class DeleteAssignmentAttachmentCommandHandler(IAssignmentAttachmentService attachmentService)
    : ICommandHandler<DeleteAssignmentAttachmentCommand, bool>
{
    public async Task<Result<bool>> HandleAsync(
        DeleteAssignmentAttachmentCommand command,
        CancellationToken cancellationToken = default)
    {
        var result = await attachmentService.DeleteAttachmentAsync(
            command.AssignmentId,
            command.AttachmentId,
            cancellationToken);

        return result.IsSuccess
            ? Result.Success(true)
            : Result.Failure<bool>(result.Error);
    }
}

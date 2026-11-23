using Eleven.Application.Assignments.DTOs;
using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Assignments.Commands;

public sealed record AddAssignmentAttachmentCommand(
    Guid AssignmentId,
    Stream? FileStream,
    string? FileName) : ICommand<AssignmentAttachmentDto>;

public class AddAssignmentAttachmentCommandValidator : AbstractValidator<AddAssignmentAttachmentCommand>
{
    public AddAssignmentAttachmentCommandValidator()
    {
        RuleFor(x => x.AssignmentId)
            .NotEmpty().WithMessage("Assignment ID is required.");

        RuleFor(x => x.FileStream)
            .NotNull()
            .OverridePropertyName("File")
            .WithMessage("Attachment file is required.");

        RuleFor(x => x.FileName)
            .NotEmpty()
            .OverridePropertyName("File")
            .WithMessage("Attachment file name is required.")
            .When(x => x.FileStream is not null);
    }
}

public class AddAssignmentAttachmentCommandHandler(IAssignmentAttachmentService attachmentService)
    : ICommandHandler<AddAssignmentAttachmentCommand, AssignmentAttachmentDto>
{
    public Task<Result<AssignmentAttachmentDto>> HandleAsync(
        AddAssignmentAttachmentCommand command,
        CancellationToken cancellationToken = default)
    {
        return attachmentService.AddAttachmentAsync(
            command.AssignmentId,
            command.FileStream!,
            command.FileName!,
            cancellationToken);
    }
}

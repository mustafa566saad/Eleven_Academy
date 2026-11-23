using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Me.Assignments.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Submissions.Submit;

public sealed record SubmitSubmissionCommand(
    Guid AssignmentId,
    SubmitSubmissionRequest Request) : ICommand<StudentSubmissionDetailDto>;

public class SubmitSubmissionCommandValidator : AbstractValidator<SubmitSubmissionCommand>
{
    public SubmitSubmissionCommandValidator()
    {
        RuleFor(x => x.AssignmentId)
            .NotEmpty().WithMessage("Assignment ID is required.");

        RuleFor(x => x.Request)
            .NotNull().WithMessage("Submission request is required.");
    }
}

public class SubmitSubmissionCommandHandler(ISubmissionService submissionService)
    : ICommandHandler<SubmitSubmissionCommand, StudentSubmissionDetailDto>
{
    public Task<Result<StudentSubmissionDetailDto>> HandleAsync(
        SubmitSubmissionCommand command,
        CancellationToken cancellationToken = default)
    {
        return submissionService.SubmitAsync(
            command.AssignmentId,
            command.Request,
            cancellationToken);
    }
}

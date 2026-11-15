using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Enrollments.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Enrollments;
using FluentValidation;

namespace Eleven.Application.Enrollments.Status;

public record ChangeEnrollmentStatusCommand(
    Guid EnrollmentId,
    EnrollmentAction Action,
    string? Reason = null) : ICommand<EnrollmentDetailDto>;

public class ChangeEnrollmentStatusCommandValidator : AbstractValidator<ChangeEnrollmentStatusCommand>
{
    public ChangeEnrollmentStatusCommandValidator()
    {
        RuleFor(x => x.EnrollmentId)
            .NotEmpty().WithMessage("Enrollment ID is required.");

        RuleFor(x => x.Action)
            .IsInEnum().WithMessage("Action must be a valid EnrollmentAction.");

        RuleFor(x => x.Reason)
            .MaximumLength(500).WithMessage("Reason cannot exceed 500 characters.");
    }
}

public class ChangeEnrollmentStatusCommandHandler(IEnrollmentStatusService statusService)
    : ICommandHandler<ChangeEnrollmentStatusCommand, EnrollmentDetailDto>
{
    public Task<Result<EnrollmentDetailDto>> HandleAsync(
        ChangeEnrollmentStatusCommand command,
        CancellationToken cancellationToken = default)
    {
        return statusService.ChangeStatusAsync(command.EnrollmentId, command.Action, command.Reason, cancellationToken);
    }
}

using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Enrollments.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Enrollments.Commands;

public record CreateEnrollmentCommand(
    Guid StudentId,
    Guid CohortId,
    Guid PlanId,
    IReadOnlyList<string>? CouponCodes = null,
    DateOnly? FirstDueDate = null,
    string? Notes = null) : ICommand<EnrollmentDetailDto>;

public class CreateEnrollmentCommandValidator : AbstractValidator<CreateEnrollmentCommand>
{
    public CreateEnrollmentCommandValidator()
    {
        RuleFor(x => x.StudentId)
            .NotEmpty().WithMessage("StudentId is required.");

        RuleFor(x => x.CohortId)
            .NotEmpty().WithMessage("CohortId is required.");

        RuleFor(x => x.PlanId)
            .NotEmpty().WithMessage("PlanId is required.");

        RuleFor(x => x.Notes)
            .MaximumLength(1000).WithMessage("Notes cannot exceed 1000 characters.")
            .When(x => !string.IsNullOrEmpty(x.Notes));

        RuleForEach(x => x.CouponCodes)
            .NotEmpty().WithMessage("Coupon code cannot be empty.")
            .When(x => x.CouponCodes != null);
    }
}

public class CreateEnrollmentCommandHandler(IEnrollmentService enrollmentService)
    : ICommandHandler<CreateEnrollmentCommand, EnrollmentDetailDto>
{
    public Task<Result<EnrollmentDetailDto>> HandleAsync(
        CreateEnrollmentCommand command,
        CancellationToken cancellationToken = default)
    {
        var request = new CreateEnrollmentRequest(
            command.StudentId,
            command.CohortId,
            command.PlanId,
            command.CouponCodes,
            command.FirstDueDate,
            command.Notes);

        return enrollmentService.CreateAsync(request, cancellationToken);
    }
}

using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Payments.Record;

public record RecordCashPaymentCommand(
    Guid EnrollmentId,
    decimal Amount,
    Guid? TargetInstallmentId = null,
    DateTimeOffset? ReceivedAt = null,
    string? Notes = null,
    string? ClientRequestId = null) : ICommand<RecordCashPaymentResult>;

public class RecordCashPaymentCommandValidator : AbstractValidator<RecordCashPaymentCommand>
{
    public RecordCashPaymentCommandValidator()
    {
        RuleFor(x => x.EnrollmentId)
            .NotEmpty().WithMessage("EnrollmentId is required.");

        RuleFor(x => x.Amount)
            .GreaterThan(0m).WithMessage("Amount must be greater than zero.")
            .Must(a => decimal.Round(a, 2) == a).WithMessage("Amount must have at most two decimal places.");

        RuleFor(x => x.Notes)
            .MaximumLength(2000).WithMessage("Notes cannot exceed 2000 characters.")
            .When(x => !string.IsNullOrEmpty(x.Notes));

        RuleFor(x => x.ClientRequestId)
            .MaximumLength(100).WithMessage("ClientRequestId cannot exceed 100 characters.")
            .When(x => !string.IsNullOrEmpty(x.ClientRequestId));
    }
}

public class RecordCashPaymentCommandHandler(IPaymentService paymentService)
    : ICommandHandler<RecordCashPaymentCommand, RecordCashPaymentResult>
{
    public Task<Result<RecordCashPaymentResult>> HandleAsync(
        RecordCashPaymentCommand command,
        CancellationToken cancellationToken = default)
    {
        var request = new RecordPaymentRequest(
            command.Amount,
            command.TargetInstallmentId,
            command.ReceivedAt,
            command.Notes,
            command.ClientRequestId);

        return paymentService.RecordCashPaymentAsync(command.EnrollmentId, request, cancellationToken);
    }
}

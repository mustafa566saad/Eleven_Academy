using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Payments.Refund;

public record RefundPaymentCommand(
    Guid PaymentId,
    string Reason) : ICommand<RefundPaymentResult>;

public class RefundPaymentCommandValidator : AbstractValidator<RefundPaymentCommand>
{
    public RefundPaymentCommandValidator()
    {
        RuleFor(x => x.PaymentId)
            .NotEmpty().WithMessage("Payment ID is required.");

        RuleFor(x => x.Reason)
            .NotEmpty().WithMessage("Reason is required.")
            .MaximumLength(500).WithMessage("Reason cannot exceed 500 characters.");
    }
}

public class RefundPaymentCommandHandler(IPaymentRefundService refundService)
    : ICommandHandler<RefundPaymentCommand, RefundPaymentResult>
{
    public Task<Result<RefundPaymentResult>> HandleAsync(
        RefundPaymentCommand command,
        CancellationToken cancellationToken = default)
    {
        return refundService.RefundAsync(command.PaymentId, command.Reason, cancellationToken);
    }
}

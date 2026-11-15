using Eleven.Application.Payments.Refund;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

public interface IPaymentRefundService
{
    Task<Result<RefundPaymentResult>> RefundAsync(
        Guid paymentId,
        string reason,
        CancellationToken cancellationToken = default);
}

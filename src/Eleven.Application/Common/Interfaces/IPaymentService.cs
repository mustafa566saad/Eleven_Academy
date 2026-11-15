using Eleven.Application.Payments.Record;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

public interface IPaymentService
{
    Task<Result<RecordCashPaymentResult>> RecordCashPaymentAsync(
        Guid enrollmentId,
        RecordPaymentRequest request,
        CancellationToken cancellationToken = default);
}

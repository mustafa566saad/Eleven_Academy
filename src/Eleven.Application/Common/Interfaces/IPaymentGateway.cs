namespace Eleven.Application.Common.Interfaces;

public sealed record PaymentInitiationRequest(
    Guid EnrollmentId,
    Guid InstallmentId,
    decimal Amount,
    string Currency,
    string CustomerEmail,
    string CustomerName,
    string CustomerPhone);

public sealed record PaymentInitiationResult(
    bool Success,
    string? CheckoutUrl,
    string? ExternalTransactionId,
    string? ErrorMessage);

public sealed record PaymentWebhookResult(
    bool Handled,
    string? ExternalTransactionId,
    string? ExternalStatus,
    decimal AmountPaid,
    bool IsSuccess);

public interface IPaymentGateway
{
    string ProviderName { get; }
    Task<PaymentInitiationResult> InitiateCheckoutAsync(PaymentInitiationRequest request, CancellationToken cancellationToken = default);
    Task<PaymentWebhookResult> HandleWebhookAsync(string payload, string signature, CancellationToken cancellationToken = default);
}


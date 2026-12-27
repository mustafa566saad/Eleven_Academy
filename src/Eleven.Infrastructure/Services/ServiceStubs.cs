using Eleven.Application.Common.Interfaces;
using Microsoft.Extensions.Logging;

namespace Eleven.Infrastructure.Services;

public class CashPaymentGateway : IPaymentGateway
{
    public string ProviderName => "Cash";

    public Task<PaymentInitiationResult> InitiateCheckoutAsync(PaymentInitiationRequest request, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new PaymentInitiationResult(
            Success: true,
            CheckoutUrl: null,
            ExternalTransactionId: $"CASH-{Guid.NewGuid():N}",
            ErrorMessage: null));
    }

    public Task<PaymentWebhookResult> HandleWebhookAsync(string payload, string signature, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new PaymentWebhookResult(
            Handled: false,
            ExternalTransactionId: null,
            ExternalStatus: null,
            AmountPaid: 0,
            IsSuccess: false));
    }
}

public class NoOpLiveSessionProvider : ILiveSessionProvider
{
    public string ProviderName => "NoOp";

    public Task<LiveSessionResult> CreateSessionAsync(LiveSessionCreateRequest request, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new LiveSessionResult(
            Success: true,
            Provider: ProviderName,
            JoinUrl: null,
            ExternalEventId: null,
            ErrorMessage: null));
    }

    public Task<string?> GetJoinUrlAsync(string externalEventId, string userIdentifier, CancellationToken cancellationToken = default)
    {
        return Task.FromResult<string?>(null);
    }
}

public class LoggingEmailService : IEmailService
{
    public bool CanSend => false;

    private readonly ILogger<LoggingEmailService> _logger;

    public LoggingEmailService(ILogger<LoggingEmailService> logger)
    {
        _logger = logger;
    }

    public Task SendEmailAsync(string to, string subject, string body, bool isHtml = true, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Sending email to {Recipient} with subject '{Subject}'", to, subject);
        return Task.CompletedTask;
    }
}

public class LoggingNotificationSender : INotificationSender
{
    private readonly ILogger<LoggingNotificationSender> _logger;

    public LoggingNotificationSender(ILogger<LoggingNotificationSender> logger)
    {
        _logger = logger;
    }

    public Task SendAsync(NotificationMessage message, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Sending notification to user {UserId} of type {Type}: {Title}", message.UserId, message.Type, message.Title);
        return Task.CompletedTask;
    }
}


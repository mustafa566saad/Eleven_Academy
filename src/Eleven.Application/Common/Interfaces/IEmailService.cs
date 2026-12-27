namespace Eleven.Application.Common.Interfaces;

public interface IEmailService
{
    bool CanSend { get; }
    Task SendEmailAsync(string to, string subject, string body, bool isHtml = true, CancellationToken cancellationToken = default);
}


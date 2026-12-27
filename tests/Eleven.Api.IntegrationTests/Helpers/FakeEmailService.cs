using System.Collections.Concurrent;
using Eleven.Application.Common.Interfaces;

namespace Eleven.Api.IntegrationTests.Helpers;

public sealed record SentEmailRecord(string To, string Subject, string Body, bool IsHtml);

public sealed class FakeEmailService : IEmailService
{
    public bool CanSend => true;

    private readonly ConcurrentQueue<SentEmailRecord> _sent = new();

    public bool ShouldThrow { get; set; }

    public IReadOnlyList<SentEmailRecord> SentEmails => _sent.ToArray();

    public void Clear()
    {
        while (_sent.TryDequeue(out _))
        {
        }
    }

    public Task SendEmailAsync(
        string to,
        string subject,
        string body,
        bool isHtml = true,
        CancellationToken cancellationToken = default)
    {
        if (ShouldThrow)
        {
            throw new InvalidOperationException("Simulated SMTP failure.");
        }

        _sent.Enqueue(new SentEmailRecord(to, subject, body, isHtml));
        return Task.CompletedTask;
    }
}

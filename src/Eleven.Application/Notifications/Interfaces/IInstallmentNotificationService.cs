namespace Eleven.Application.Notifications.Interfaces;

public sealed record InstallmentNotificationRunResult(int DueSoonSent, int OverdueSent);

public interface IInstallmentNotificationService
{
    Task<InstallmentNotificationRunResult> RunAsync(CancellationToken ct = default);
}

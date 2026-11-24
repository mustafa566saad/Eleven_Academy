using Eleven.Application.Notifications.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Notifications;

public sealed class InstallmentNotificationHostedService(
    IServiceProvider serviceProvider,
    IOptions<NotificationJobOptions> options,
    ILogger<InstallmentNotificationHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var opts = options.Value;
        if (!opts.InstallmentJobEnabled)
        {
            logger.LogInformation("InstallmentNotificationHostedService is disabled via Notifications:InstallmentJobEnabled.");
            return;
        }

        var intervalHours = Math.Max(1, opts.IntervalHours);
        logger.LogInformation(
            "InstallmentNotificationHostedService started with interval {IntervalHours}h.",
            intervalHours);

        await RunOnceAsync(stoppingToken);

        using var timer = new PeriodicTimer(TimeSpan.FromHours(intervalHours));
        while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
        {
            await RunOnceAsync(stoppingToken);
        }
    }

    public async Task RunOnceAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var scope = serviceProvider.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<IInstallmentNotificationService>();
            var result = await service.RunAsync(cancellationToken);

            logger.LogInformation(
                "Installment notification run completed. DueSoonSent={DueSoonSent}, OverdueSent={OverdueSent}.",
                result.DueSoonSent,
                result.OverdueSent);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Host is shutting down gracefully.
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "An error occurred during installment notification execution.");
        }
    }
}

using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Domain.Enrollments;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Catalog.Enrollments;

public class OverdueDetectionHostedService : BackgroundService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly IConfiguration _configuration;
    private readonly ILogger<OverdueDetectionHostedService> _logger;

    public OverdueDetectionHostedService(
        IServiceProvider serviceProvider,
        IConfiguration configuration,
        ILogger<OverdueDetectionHostedService> logger)
    {
        _serviceProvider = serviceProvider;
        _configuration = configuration;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var isEnabled = _configuration.GetValue<bool>("Overdue:Enabled", true);
        if (!isEnabled)
        {
            _logger.LogInformation("OverdueDetectionHostedService is disabled via Overdue:Enabled configuration.");
            return;
        }

        var intervalHours = _configuration.GetValue<int>("Overdue:IntervalHours", 24);
        if (intervalHours <= 0)
        {
            intervalHours = 24;
        }

        _logger.LogInformation("OverdueDetectionHostedService started with interval {IntervalHours}h.", intervalHours);

        // Run once at startup
        await RunDetectionAsync(stoppingToken);

        using var timer = new PeriodicTimer(TimeSpan.FromHours(intervalHours));
        while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
        {
            await RunDetectionAsync(stoppingToken);
        }
    }

    public async Task RunDetectionAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var scope = _serviceProvider.CreateScope();
            var overdueService = scope.ServiceProvider.GetRequiredService<IOverdueDetectionService>();
            var dateTimeProvider = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
            var academyOptions = scope.ServiceProvider.GetRequiredService<IOptions<AcademyOptions>>();

            var now = dateTimeProvider.UtcNowOffset;
            var tz = academyOptions.Value.GetTimeZoneInfo();
            var today = AcademyDate.Today(now, tz);

            var updatedCount = await overdueService.MarkOverdueAsync(today, cancellationToken);
            _logger.LogInformation("Overdue detection completed for {Today}. Marked {Count} installments as Overdue.", today, updatedCount);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Host is shutting down gracefully
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An error occurred during overdue detection execution.");
        }
    }
}

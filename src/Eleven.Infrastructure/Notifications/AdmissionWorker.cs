using Eleven.Application.Admissions;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Admissions;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Eleven.Infrastructure.Notifications;

public sealed class AdmissionWorker(IServiceScopeFactory scopes, ILogger<AdmissionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var services = scope.ServiceProvider;
                await services.GetRequiredService<IAdmissions>().Sweep(stoppingToken);
                await Deliver(services, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex) { logger.LogWarning("Admission job failed with {Failure}", ex.GetType().Name); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    internal static async Task Deliver(IServiceProvider services, CancellationToken ct)
    {
        var db = services.GetRequiredService<ElevenDbContext>();
        var mail = services.GetRequiredService<IEmailService>();
        var clock = services.GetRequiredService<IDateTimeProvider>();
        var now = clock.UtcNowOffset;
        var pending = db.Set<AdmissionEmail>().Where(x => x.SentAt == null && (x.RetryAt == null || x.RetryAt <= now));
        var items = await (from item in pending
            join user in db.Users on item.Notification.UserId equals user.Id
            orderby item.Notification.CreatedAt
            select new { item.NotificationId, user.Email, item.Notification.Title, item.Notification.Message }).Take(100).ToListAsync(ct);
        foreach (var item in items)
        {
            var claimed = await pending.Where(x => x.NotificationId == item.NotificationId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.RetryAt, now.AddMinutes(5)), ct);
            if (claimed == 0) continue;
            if (item.Email != null) await mail.SendEmailAsync(item.Email, item.Title, item.Message, false, ct);
            await db.Set<AdmissionEmail>().Where(x => x.NotificationId == item.NotificationId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.SentAt, clock.UtcNowOffset), ct);
        }
    }
}

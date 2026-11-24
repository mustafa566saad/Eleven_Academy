using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Application.Notifications.Interfaces;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Notifications;
using Eleven.Infrastructure.Notifications;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Catalog.Notifications;

public sealed class InstallmentNotificationService(
    ElevenDbContext dbContext,
    Eleven.Application.Notifications.Interfaces.INotificationSender notificationSender,
    IDateTimeProvider dateTimeProvider,
    IOptions<AcademyOptions> academyOptions,
    IOptions<NotificationJobOptions> jobOptions) : IInstallmentNotificationService
{
    public async Task<InstallmentNotificationRunResult> RunAsync(CancellationToken ct = default)
    {
        var today = AcademyDate.Today(dateTimeProvider.UtcNowOffset, academyOptions.Value.GetTimeZoneInfo());
        var leadDays = jobOptions.Value.DueSoonLeadDays;
        var cutoff = today.AddDays(leadDays);

        var dueSoonRows = await (
            from i in dbContext.Installments.AsNoTracking()
            join e in dbContext.Enrollments.AsNoTracking() on i.EnrollmentId equals e.Id
            join u in dbContext.Users.AsNoTracking() on e.StudentId equals u.Id
            where i.Status == InstallmentStatus.Pending &&
                  i.PaidAmount < i.Amount &&
                  i.DueDate > today &&
                  i.DueDate <= cutoff &&
                  (e.Status == EnrollmentStatus.Active || e.Status == EnrollmentStatus.Suspended) &&
                  !e.IsDeleted &&
                  u.IsActive &&
                  !u.IsDeleted &&
                  !dbContext.Notifications.Any(n =>
                      n.Type == NotificationType.InstallmentDueSoon &&
                      n.RelatedEntityId == i.Id &&
                      n.UserId == e.StudentId)
            select new
            {
                Candidate = new InstallmentReminderCandidate(
                    i.Id,
                    e.StudentId,
                    e.Status,
                    i.Status,
                    i.Amount,
                    i.PaidAmount,
                    i.DueDate),
                u.Email
            })
            .ToListAsync(ct);

        var dueSoonSent = 0;
        foreach (var row in dueSoonRows)
        {
            if (!InstallmentReminderRules.IsDueSoon(row.Candidate, today, leadDays, alreadyNotified: false))
            {
                continue;
            }

            var remaining = row.Candidate.Amount - row.Candidate.PaidAmount;
            var content = NotificationMessageBuilder.ForInstallmentDueSoon(remaining, row.Candidate.DueDate);

            await notificationSender.SendAsync(
                [new NotificationRecipient(row.Candidate.StudentId, row.Email)],
                NotificationType.InstallmentDueSoon,
                content,
                relatedEntityId: row.Candidate.InstallmentId,
                sendEmail: true,
                ct);

            dueSoonSent++;
        }

        var overdueRows = await (
            from i in dbContext.Installments.AsNoTracking()
            join e in dbContext.Enrollments.AsNoTracking() on i.EnrollmentId equals e.Id
            join u in dbContext.Users.AsNoTracking() on e.StudentId equals u.Id
            where i.Status == InstallmentStatus.Overdue &&
                  i.PaidAmount < i.Amount &&
                  (e.Status == EnrollmentStatus.Active || e.Status == EnrollmentStatus.Suspended) &&
                  !e.IsDeleted &&
                  u.IsActive &&
                  !u.IsDeleted &&
                  !dbContext.Notifications.Any(n =>
                      n.Type == NotificationType.InstallmentOverdue &&
                      n.RelatedEntityId == i.Id &&
                      n.UserId == e.StudentId)
            select new
            {
                Candidate = new InstallmentReminderCandidate(
                    i.Id,
                    e.StudentId,
                    e.Status,
                    i.Status,
                    i.Amount,
                    i.PaidAmount,
                    i.DueDate),
                u.Email
            })
            .ToListAsync(ct);

        var overdueSent = 0;
        foreach (var row in overdueRows)
        {
            if (!InstallmentReminderRules.IsOverdue(row.Candidate, alreadyNotified: false))
            {
                continue;
            }

            var remaining = row.Candidate.Amount - row.Candidate.PaidAmount;
            var content = NotificationMessageBuilder.ForInstallmentOverdue(remaining, row.Candidate.DueDate);

            await notificationSender.SendAsync(
                [new NotificationRecipient(row.Candidate.StudentId, row.Email)],
                NotificationType.InstallmentOverdue,
                content,
                relatedEntityId: row.Candidate.InstallmentId,
                sendEmail: true,
                ct);

            overdueSent++;
        }

        return new InstallmentNotificationRunResult(dueSoonSent, overdueSent);
    }
}

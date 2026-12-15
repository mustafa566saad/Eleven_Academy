using Eleven.Application.Admissions;
using Eleven.Application.Admissions.DTOs;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Domain.Admissions;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using System.Text.Json;
using Status = Eleven.Domain.Admissions.EnrollmentRequestStatus;
using Eleven.Domain.Notifications;
using Microsoft.Extensions.Configuration;

namespace Eleven.Infrastructure.Catalog.Admissions;

public sealed partial class AdmissionService
{
    private Task Notify(EnrollmentRequest r, string key, DateTimeOffset now, CancellationToken ct, bool admins = false) =>
        AdmissionNotifications.Enqueue(db, r.Id, admins ? null : r.StudentId, key, now, ct, r.Reason);

    private async Task Available(EnrollmentRequest r, DateTimeOffset now, CancellationToken ct)
    {
        var ids = r.Seats.Select(s => s.CohortId).ToArray();
        await AdmissionNotifications.Waiting(db, ids, now, ct);
    }

    private async Task Expire(EnrollmentRequest r, DateTimeOffset now, CancellationToken ct)
    {
        if (!r.Move(Status.Expired, now, null)) return;
        await Notify(r, "Expired", now, ct);
        await Available(r, now, ct);
    }

    public async Task Sweep(CancellationToken ct)
    {
        await db.WriteAsync<bool>(async () =>
        {
            var now = clock.UtcNowOffset;
            var until = now.AddHours(Math.Clamp(config.GetValue("Admissions:ReminderHours", 6), 0, 8760));
            var rows = await Requests.Where(r => r.Status == Status.Approved &&
                (r.Deadline <= now || !r.ReminderSent && r.Deadline <= until)).OrderBy(r => r.Deadline).Take(100).ToListAsync(ct);
            foreach (var r in rows)
            {
                if (r.Deadline <= now) await Expire(r, now, ct);
                else
                {
                    r.ReminderSent = true;
                    await Notify(r, "Reminder", now, ct);
                }
            }
            return true;
        }, ct);
    }
}

internal static class AdmissionNotifications
{
    internal static async Task Waiting(ElevenDbContext db, Guid[] ids, DateTimeOffset now, CancellationToken ct)
    {
        var next = await db.EnrollmentRequests.Where(x => x.Status == Status.Waitlisted &&
            x.Seats.Any(s => ids.Contains(s.CohortId))).OrderBy(x => x.WaitlistedAt).ThenBy(x => x.Number)
            .Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
        if (next.HasValue) await Enqueue(db, next.Value, null, "Seat", now, ct);
    }

    internal static async Task Enqueue(ElevenDbContext db, Guid id, Guid? student, string key, DateTimeOffset now,
        CancellationToken ct, string? reason = null)
    {
        var users = db.Users.Where(u => u.IsActive);
        users = student.HasValue ? users.Where(u => u.Id == student) :
            users.Where(u => db.UserRoles.Any(ur => ur.UserId == u.Id && (db.RolePermissions.Any(r =>
                r.RoleId == ur.RoleId && r.Permission.Code == Permissions.AdmissionsRead) ||
                db.Roles.Any(r => r.Id == ur.RoleId && r.Name == Roles.SuperAdmin))));
        foreach (var user in await users.Select(u => new { u.Id, u.PreferredLanguage }).ToListAsync(ct))
        {
            var notification = new Notification
            {
                Id = Guid.NewGuid(), RelatedEntityId = id, UserId = user.Id, Type = NotificationType.Admission, CreatedAt = now,
                Title = AdmissionText.Get("Title", user.PreferredLanguage),
                Message = (AdmissionText.Get(key, user.PreferredLanguage) + " " + reason).Trim()
            };
            db.Add(new AdmissionEmail { NotificationId = notification.Id, Notification = notification });
        }
    }
}

using Eleven.Application.Common.Interfaces;
using Eleven.Application.Notifications.DTOs;
using Eleven.Application.Notifications.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Notifications;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Notifications;

public sealed class PublishAnnouncementService(
    ElevenDbContext dbContext,
    Eleven.Application.Notifications.Interfaces.INotificationSender notificationSender,
    IDateTimeProvider dateTimeProvider,
    ICurrentUserService currentUserService,
    IInstructorOwnershipService ownershipService) : IPublishAnnouncementService
{
    public async Task<Result<PublishAnnouncementResponse>> PublishAsync(
        Guid id,
        CancellationToken ct = default)
    {
        var announcement = await dbContext.Announcements
            .FirstOrDefaultAsync(a => a.Id == id, ct);

        if (announcement is null)
        {
            return Result.Failure<PublishAnnouncementResponse>(
                Error.NotFound(NotificationErrors.AnnouncementNotFound, $"Announcement '{id}' was not found."));
        }

        var hasGlobalAccess = !currentUserService.IsAuthenticated
            || currentUserService.HasPermission(Permissions.CohortsAccessAny)
            || currentUserService.Roles.Contains(Roles.Admin, StringComparer.OrdinalIgnoreCase)
            || currentUserService.Roles.Contains(Roles.SuperAdmin, StringComparer.OrdinalIgnoreCase);

        if (!hasGlobalAccess)
        {
            if (announcement.AudienceType != AnnouncementAudienceType.Cohort || !announcement.AudienceCohortId.HasValue)
            {
                return Result.Failure<PublishAnnouncementResponse>(
                    Error.Forbidden("Access.NotCohortInstructor", "Instructors can only publish cohort-scoped announcements for their own cohorts."));
            }

            var ownership = await ownershipService.EnsureCanManageCohortAsync(announcement.AudienceCohortId.Value, ct);
            if (!ownership.IsSuccess)
            {
                return Result.Failure<PublishAnnouncementResponse>(ownership.Error);
            }
        }

        if (!AnnouncementRules.CanPublish(announcement.IsPublished))
        {
            return Result.Failure<PublishAnnouncementResponse>(
                Error.Conflict(
                    NotificationErrors.AnnouncementAlreadyPublished,
                    "Announcement has already been published."));
        }

        var now = dateTimeProvider.UtcNowOffset;
        announcement.IsPublished = true;
        announcement.PublishedAt = now;

        await dbContext.SaveChangesAsync(ct);

        var recipients = await ResolveRecipientsAsync(
            announcement.AudienceType,
            announcement.AudienceCohortId,
            announcement.AudienceRoleName,
            ct);

        var content = NotificationMessageBuilder.ForAnnouncement(announcement.Title, announcement.Body);

        await notificationSender.SendAsync(
            recipients,
            NotificationType.AnnouncementPublished,
            content,
            announcement.Id,
            sendEmail: true,
            ct);

        var dto = new AnnouncementResponse(
            announcement.Id,
            announcement.Title,
            announcement.Body,
            announcement.AudienceType,
            announcement.AudienceCohortId,
            announcement.AudienceRoleName,
            announcement.IsPublished,
            announcement.PublishedAt,
            announcement.CreatedAt,
            announcement.UpdatedAt);

        return Result.Success(new PublishAnnouncementResponse(dto, recipients.Count));
    }

    private async Task<IReadOnlyList<NotificationRecipient>> ResolveRecipientsAsync(
        AnnouncementAudienceType audienceType,
        Guid? cohortId,
        string? roleName,
        CancellationToken ct)
    {
        switch (audienceType)
        {
            case AnnouncementAudienceType.All:
                return await dbContext.Users
                    .AsNoTracking()
                    .Where(u => u.IsActive && !u.IsDeleted)
                    .Select(u => new NotificationRecipient(u.Id, u.Email))
                    .ToListAsync(ct);

            case AnnouncementAudienceType.Cohort:
                if (!cohortId.HasValue)
                {
                    return [];
                }

                return await (
                    from e in dbContext.Enrollments.AsNoTracking()
                    join u in dbContext.Users.AsNoTracking() on e.StudentId equals u.Id
                    where e.CohortId == cohortId.Value &&
                          e.Status == EnrollmentStatus.Active &&
                          u.IsActive &&
                          !u.IsDeleted
                    select new NotificationRecipient(u.Id, u.Email)
                ).Distinct().ToListAsync(ct);

            case AnnouncementAudienceType.Role:
                if (string.IsNullOrWhiteSpace(roleName))
                {
                    return [];
                }

                var normalized = roleName.Trim().ToUpperInvariant();
                return await (
                    from ur in dbContext.UserRoles.AsNoTracking()
                    join r in dbContext.Roles.AsNoTracking() on ur.RoleId equals r.Id
                    join u in dbContext.Users.AsNoTracking() on ur.UserId equals u.Id
                    where r.NormalizedName == normalized &&
                          u.IsActive &&
                          !u.IsDeleted
                    select new NotificationRecipient(u.Id, u.Email)
                ).Distinct().ToListAsync(ct);

            default:
                return [];
        }
    }
}

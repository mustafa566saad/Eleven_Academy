using Eleven.Application.Common.Interfaces;
using Eleven.Application.Notifications.DTOs;
using Eleven.Application.Notifications.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Notifications;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Notifications;

public sealed class MeAnnouncementQueryService(
    ElevenDbContext dbContext,
    ICurrentUserService currentUserService) : IMeAnnouncementQueryService
{
    public async Task<Result<PagedResult<StudentAnnouncementItemDto>>> GetMyAnnouncementsAsync(
        StudentAnnouncementsQuery query,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var userId = currentUserService.UserId;
        if (!userId.HasValue)
        {
            return Result.Failure<PagedResult<StudentAnnouncementItemDto>>(
                Error.Unauthorized("Auth.Unauthorized", "User is not authenticated."));
        }

        var callerId = userId.Value;
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        var baseQuery = dbContext.Announcements
            .AsNoTracking()
            .Where(a => a.IsPublished);

        if (query.CohortId.HasValue)
        {
            var cohortId = query.CohortId.Value;
            baseQuery = baseQuery.Where(a =>
                a.AudienceType == AnnouncementAudienceType.Cohort &&
                a.AudienceCohortId == cohortId &&
                dbContext.Enrollments.Any(e =>
                    e.StudentId == callerId &&
                    e.CohortId == cohortId &&
                    (e.Status == EnrollmentStatus.Active || e.Status == EnrollmentStatus.Completed)));
        }
        else
        {
            baseQuery = baseQuery.Where(a =>
                a.AudienceType == AnnouncementAudienceType.All ||
                (a.AudienceType == AnnouncementAudienceType.Cohort &&
                 a.AudienceCohortId != null &&
                 dbContext.Enrollments.Any(e =>
                     e.StudentId == callerId &&
                     e.CohortId == a.AudienceCohortId.Value &&
                     (e.Status == EnrollmentStatus.Active || e.Status == EnrollmentStatus.Completed))) ||
                (a.AudienceType == AnnouncementAudienceType.Role &&
                 a.AudienceRoleName != null &&
                 dbContext.UserRoles.Any(ur =>
                     ur.UserId == callerId &&
                     dbContext.Roles.Any(r =>
                         r.Id == ur.RoleId &&
                         r.Name == a.AudienceRoleName))));
        }

        var totalCount = await baseQuery.CountAsync(ct);

        var items = await baseQuery
            .OrderByDescending(a => a.PublishedAt)
            .ThenByDescending(a => a.CreatedAt)
            .ThenBy(a => a.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new StudentAnnouncementItemDto(
                a.Id,
                a.Title,
                a.Body,
                a.AudienceType,
                a.AudienceCohortId,
                a.AudienceRoleName,
                a.PublishedAt))
            .ToListAsync(ct);

        return Result.Success(new PagedResult<StudentAnnouncementItemDto>(items, totalCount, page, pageSize));
    }
}

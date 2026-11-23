using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Enrollments;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Assignments;

public class AssignmentAttachmentFileAccessRule(
    ElevenDbContext dbContext,
    IEnrollmentAccessService enrollmentAccessService,
    IInstructorOwnershipService instructorOwnershipService) : IFileAccessRule
{
    public bool AppliesTo(string key) =>
        !string.IsNullOrEmpty(key) &&
        key.StartsWith("private/assignments/", StringComparison.OrdinalIgnoreCase);

    public async Task<bool> CanAccessAsync(string key, ICurrentUserService user)
    {
        if (user is null || !user.IsAuthenticated || !user.UserId.HasValue)
        {
            return false;
        }

        var attachment = await (
            from att in dbContext.AssignmentAttachments.AsNoTracking()
            join a in dbContext.Assignments.AsNoTracking() on att.AssignmentId equals a.Id
            where att.FileKey == key && !att.IsDeleted && !a.IsDeleted
            select new { a.CohortId }
        ).FirstOrDefaultAsync();

        if (attachment is null)
        {
            return false;
        }

        var studentAccess = await enrollmentAccessService.CheckAsync(user.UserId.Value, attachment.CohortId);
        if (studentAccess == AccessDecision.Allowed)
        {
            return true;
        }

        return await instructorOwnershipService.IsInstructorOfCohortAsync(user.UserId.Value, attachment.CohortId);
    }
}

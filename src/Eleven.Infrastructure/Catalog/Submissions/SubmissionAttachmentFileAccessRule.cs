using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Enrollments;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Submissions;

public class SubmissionAttachmentFileAccessRule(
    ElevenDbContext dbContext,
    IEnrollmentAccessService enrollmentAccessService,
    IInstructorOwnershipService instructorOwnershipService) : IFileAccessRule
{
    public bool AppliesTo(string key) =>
        !string.IsNullOrEmpty(key) &&
        key.StartsWith("private/submissions/", StringComparison.OrdinalIgnoreCase);

    public async Task<bool> CanAccessAsync(string key, ICurrentUserService user)
    {
        if (user is null || !user.IsAuthenticated || !user.UserId.HasValue)
        {
            return false;
        }

        var info = await (
            from att in dbContext.SubmissionAttachments.AsNoTracking()
            join s in dbContext.Submissions.AsNoTracking() on att.SubmissionId equals s.Id
            join a in dbContext.Assignments.AsNoTracking() on s.AssignmentId equals a.Id
            where att.FileKey == key && !att.IsDeleted && !s.IsDeleted && !a.IsDeleted
            select new { s.StudentId, a.CohortId }
        ).FirstOrDefaultAsync();

        if (info is null)
        {
            return false;
        }

        var userId = user.UserId.Value;

        if (userId == info.StudentId &&
            await enrollmentAccessService.CheckAsync(userId, info.CohortId) == AccessDecision.Allowed)
        {
            return true;
        }

        return await instructorOwnershipService.IsInstructorOfCohortAsync(userId, info.CohortId);
    }
}

using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Enrollments;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Materials;

public class MaterialFileAccessRule(
    ElevenDbContext dbContext,
    IEnrollmentAccessService enrollmentAccessService,
    IInstructorOwnershipService instructorOwnershipService) : IFileAccessRule
{
    public bool AppliesTo(string key) =>
        !string.IsNullOrEmpty(key) &&
        key.StartsWith("private/materials/", StringComparison.OrdinalIgnoreCase);

    public async Task<bool> CanAccessAsync(string key, ICurrentUserService user)
    {
        if (user is null || !user.IsAuthenticated || !user.UserId.HasValue)
        {
            return false;
        }

        var material = await dbContext.Materials
            .AsNoTracking()
            .Where(m => m.FileKey == key && !m.IsDeleted)
            .Select(m => new { m.CohortId })
            .FirstOrDefaultAsync();

        if (material is null)
        {
            return false;
        }

        var studentAccess = await enrollmentAccessService.CheckAsync(user.UserId.Value, material.CohortId);
        if (studentAccess == AccessDecision.Allowed)
        {
            return true;
        }

        return await instructorOwnershipService.IsInstructorOfCohortAsync(user.UserId.Value, material.CohortId);
    }
}

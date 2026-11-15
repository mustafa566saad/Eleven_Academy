using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Domain.Enrollments;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Catalog.Enrollments;

public class EnrollmentAccessService(
    ElevenDbContext dbContext,
    IGraceDaysProvider graceDaysProvider,
    IDateTimeProvider dateTimeProvider,
    IOptions<AcademyOptions> academyOptions) : IEnrollmentAccessService
{
    public async Task<AccessDecision> CheckAsync(
        Guid studentId,
        Guid cohortId,
        CancellationToken cancellationToken = default)
    {
        var enrollments = await dbContext.Enrollments
            .Include(e => e.Installments)
            .AsNoTracking()
            .Where(e => e.StudentId == studentId && e.CohortId == cohortId)
            .ToListAsync(cancellationToken);

        if (enrollments.Count == 0)
        {
            return AccessDecision.NotEnrolled;
        }

        var enrollment = enrollments.FirstOrDefault(e => e.Status == EnrollmentStatus.Active || e.Status == EnrollmentStatus.Completed)
            ?? enrollments.OrderByDescending(e => e.CreatedAt).First();

        var now = dateTimeProvider.UtcNowOffset;
        var tz = academyOptions.Value.GetTimeZoneInfo();
        var today = AcademyDate.Today(now, tz);

        var states = enrollment.Installments
            .Select(i => new InstallmentState(i.Id, i.Sequence, i.DueDate, i.Amount, i.PaidAmount, i.Status))
            .ToList();

        var graceDays = await graceDaysProvider.GetGraceDaysAsync(cancellationToken);

        return EnrollmentAccessPolicy.HasAccess(enrollment.Status, states, today, graceDays);
    }
}

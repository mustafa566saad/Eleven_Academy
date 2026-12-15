using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Domain.Enrollments;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Catalog.Enrollments;

public class EnrollmentAccessService(
    ElevenDbContext dbContext,
    IGraceDaysProvider graceDaysProvider,
    IEnforcePaymentBlockProvider enforcePaymentBlockProvider,
    IDateTimeProvider dateTimeProvider,
    IOptions<AcademyOptions> academyOptions,
    ILogger<EnrollmentAccessService> logger) : IEnrollmentAccessService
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

        if (enrollment.BillingEnrollmentId is Guid billing && enrollment.Status == EnrollmentStatus.Active)
        {
            var parent = await dbContext.Enrollments.AsNoTracking().Include(e => e.Installments)
                .SingleOrDefaultAsync(e => e.Id == billing && e.StudentId == studentId, cancellationToken);
            if (parent == null) return AccessDecision.NotEnrolled;
            enrollment = parent;
        }

        var states = enrollment.Installments
            .Select(i => new InstallmentState(i.Id, i.Sequence, i.DueDate, i.Amount, i.PaidAmount, i.Status))
            .ToList();

        var graceDays = await graceDaysProvider.GetGraceDaysAsync(cancellationToken);

        var decision = EnrollmentAccessPolicy.HasAccess(enrollment.Status, states, today, graceDays);

        if (decision == AccessDecision.DeniedOverdue)
        {
            var isBlockEnforced = await enforcePaymentBlockProvider.IsPaymentBlockEnforcedAsync(cancellationToken);
            if (!isBlockEnforced)
            {
                logger.LogInformation("Payment block bypassed for student {StudentId} in cohort {CohortId} because EnforcePaymentBlock is false.", studentId, cohortId);
                return AccessDecision.Allowed;
            }
        }

        return decision;
    }
}

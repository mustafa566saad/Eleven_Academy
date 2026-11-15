using Eleven.Application.Common.Interfaces;
using Eleven.Application.Me.Cohorts.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Enrollments;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Enrollments;

public class StudentCohortSessionQueryService(
    ElevenDbContext dbContext,
    ICurrentUserService currentUserService,
    IEnrollmentAccessService accessService) : IStudentCohortSessionQueryService
{
    public async Task<Result<IReadOnlyList<StudentCohortSessionDto>>> GetCohortSessionsAsync(
        Guid cohortId,
        CancellationToken cancellationToken = default)
    {
        var studentId = currentUserService.UserId;
        if (!studentId.HasValue)
        {
            return Result.Failure<IReadOnlyList<StudentCohortSessionDto>>(
                Error.Unauthorized("Auth.Unauthorized", "User is not authenticated."));
        }

        var decision = await accessService.CheckAsync(studentId.Value, cohortId, cancellationToken);
        switch (decision)
        {
            case AccessDecision.DeniedOverdue:
                return Result.Failure<IReadOnlyList<StudentCohortSessionDto>>(
                    Error.Forbidden("Access.PaymentOverdue", "Enrollment payment is overdue."));
            case AccessDecision.DeniedStatus:
                return Result.Failure<IReadOnlyList<StudentCohortSessionDto>>(
                    Error.Forbidden("Access.NotActive", "Enrollment is not active."));
            case AccessDecision.NotEnrolled:
                return Result.Failure<IReadOnlyList<StudentCohortSessionDto>>(
                    Error.Forbidden("Access.NotEnrolled", "Student is not enrolled in this cohort."));
            case AccessDecision.Allowed:
                break;
            default:
                return Result.Failure<IReadOnlyList<StudentCohortSessionDto>>(
                    Error.Forbidden("Access.Forbidden", "Access denied."));
        }

        var sessions = await dbContext.Sessions
            .AsNoTracking()
            .Where(s => s.CohortId == cohortId)
            .OrderBy(s => s.DisplayOrder)
            .Select(s => new StudentCohortSessionDto(
                s.Id,
                s.CohortId,
                s.Title,
                s.Description,
                s.Type,
                s.StartsAt,
                s.EndsAt,
                s.MeetingLink,
                s.Room,
                s.DisplayOrder))
            .ToListAsync(cancellationToken);

        return Result.Success<IReadOnlyList<StudentCohortSessionDto>>(sessions);
    }
}

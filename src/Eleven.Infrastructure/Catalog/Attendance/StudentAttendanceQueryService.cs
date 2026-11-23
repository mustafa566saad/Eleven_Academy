using Eleven.Application.Attendance.DTOs;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Attendance;
using Eleven.Domain.Common;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Enums;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Attendance;

public sealed class StudentAttendanceQueryService(
    ElevenDbContext dbContext,
    ICurrentUserService currentUserService,
    IEnrollmentAccessService accessService) : IStudentAttendanceQueryService
{
    public async Task<Result<StudentCohortAttendanceDto>> GetMyAttendanceAsync(
        Guid cohortId,
        DateTimeOffset? from = null,
        DateTimeOffset? to = null,
        CancellationToken ct = default)
    {
        var studentId = currentUserService.UserId;
        if (!studentId.HasValue)
        {
            return Result.Failure<StudentCohortAttendanceDto>(
                Error.Unauthorized("Auth.Unauthorized", "User is not authenticated."));
        }

        var decision = await accessService.CheckAsync(studentId.Value, cohortId, ct);
        switch (decision)
        {
            case AccessDecision.DeniedOverdue:
                return Result.Failure<StudentCohortAttendanceDto>(
                    Error.Forbidden("Access.PaymentOverdue", "Enrollment payment is overdue."));
            case AccessDecision.DeniedStatus:
                return Result.Failure<StudentCohortAttendanceDto>(
                    Error.Forbidden("Access.NotActive", "Enrollment is not active."));
            case AccessDecision.NotEnrolled:
                return Result.Failure<StudentCohortAttendanceDto>(
                    Error.Forbidden("Access.NotEnrolled", "Student is not enrolled in this cohort."));
            case AccessDecision.Allowed:
                break;
            default:
                return Result.Failure<StudentCohortAttendanceDto>(
                    Error.Forbidden("Access.Forbidden", "Access denied."));
        }

        var fromDate = from;
        var toDate = to;
        var callerId = studentId.Value;

        var items = await (
            from r in dbContext.AttendanceRecords.AsNoTracking()
            join s in dbContext.Sessions.AsNoTracking() on r.SessionId equals s.Id
            where r.StudentId == callerId &&
                  s.CohortId == cohortId &&
                  (s.Type == SessionType.Live || s.Type == SessionType.InPerson) &&
                  (!fromDate.HasValue || s.StartsAt >= fromDate.Value) &&
                  (!toDate.HasValue || s.StartsAt <= toDate.Value)
            orderby s.StartsAt, s.DisplayOrder, s.Id
            select new StudentAttendanceItemDto(
                s.Id,
                s.Title,
                s.StartsAt,
                r.Status)
        ).ToListAsync(ct);

        var counts = new AttendanceCounts(
            Present: items.Count(i => i.Status == AttendanceStatus.Present),
            Absent: items.Count(i => i.Status == AttendanceStatus.Absent),
            Late: items.Count(i => i.Status == AttendanceStatus.Late),
            Excused: items.Count(i => i.Status == AttendanceStatus.Excused));

        var summarized = AttendanceCalculator.Summarize(counts);
        var summaryDto = new StudentAttendanceSummaryBlockDto(
            summarized.Counts.Present,
            summarized.Counts.Absent,
            summarized.Counts.Late,
            summarized.Counts.Excused,
            summarized.Percentage);

        return Result.Success(new StudentCohortAttendanceDto(cohortId, items, summaryDto));
    }
}

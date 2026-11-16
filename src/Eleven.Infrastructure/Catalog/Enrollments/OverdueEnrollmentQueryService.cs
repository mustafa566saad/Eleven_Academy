using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Application.Enrollments.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Enrollments;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Catalog.Enrollments;

public class OverdueEnrollmentQueryService(
    ElevenDbContext dbContext,
    IGraceDaysProvider graceDaysProvider,
    IDateTimeProvider dateTimeProvider,
    IOptions<AcademyOptions> academyOptions) : IOverdueEnrollmentQueryService
{
    public async Task<Result<PagedResult<OverdueEnrollmentDto>>> GetOverdueEnrollmentsAsync(
        Guid? cohortId,
        Guid? studentId,
        bool? exceedsGrace,
        int? minDaysOverdue,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var now = dateTimeProvider.UtcNowOffset;
        var tz = academyOptions.Value.GetTimeZoneInfo();
        var today = AcademyDate.Today(now, tz);
        var graceDays = await graceDaysProvider.GetGraceDaysAsync(cancellationToken);

        var baseQuery =
            from e in dbContext.Enrollments.AsNoTracking()
            where e.Status == EnrollmentStatus.Active || e.Status == EnrollmentStatus.Suspended
            join u in dbContext.Users.AsNoTracking() on e.StudentId equals u.Id
            let overdueInst = e.Installments.Where(i =>
                i.Status != InstallmentStatus.Waived &&
                i.PaidAmount < i.Amount &&
                i.DueDate < today)
            where overdueInst.Any()
            select new
            {
                EnrollmentId = e.Id,
                StudentId = e.StudentId,
                FirstName = u.FirstName,
                LastName = u.LastName,
                StudentPhone = u.PhoneNumber ?? u.Phone,
                CohortId = e.CohortId,
                CohortCode = e.Cohort.Code,
                CourseName = e.Cohort.Course!.Translations
                    .Select(t => t.Title)
                    .FirstOrDefault(),
                Status = e.Status,
                OverdueAmount = overdueInst.Sum(i => i.Amount - i.PaidAmount),
                OverdueCount = overdueInst.Count(),
                OldestOverdueDays = overdueInst.Max(i => (int?)EF.Functions.DateDiffDay(i.DueDate, today)) ?? 0
            };

        if (cohortId.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.CohortId == cohortId.Value);
        }

        if (studentId.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.StudentId == studentId.Value);
        }

        if (minDaysOverdue.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.OldestOverdueDays >= minDaysOverdue.Value);
        }

        if (exceedsGrace.HasValue)
        {
            if (exceedsGrace.Value)
            {
                baseQuery = baseQuery.Where(x => x.OldestOverdueDays > graceDays);
            }
            else
            {
                baseQuery = baseQuery.Where(x => x.OldestOverdueDays <= graceDays);
            }
        }

        var totalCount = await baseQuery.CountAsync(cancellationToken);
        if (totalCount == 0)
        {
            return Result.Success(PagedResult<OverdueEnrollmentDto>.Empty(page, pageSize));
        }

        var rows = await baseQuery
            .OrderByDescending(x => x.OldestOverdueDays)
            .ThenByDescending(x => x.EnrollmentId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var dtos = rows.Select(x =>
        {
            var fullName = $"{x.FirstName} {x.LastName}".Trim();
            return new OverdueEnrollmentDto(
                EnrollmentId: x.EnrollmentId,
                StudentId: x.StudentId,
                StudentName: string.IsNullOrWhiteSpace(fullName) ? null : fullName,
                StudentPhone: string.IsNullOrWhiteSpace(x.StudentPhone) ? null : x.StudentPhone,
                CohortId: x.CohortId,
                CohortCode: x.CohortCode,
                CourseName: x.CourseName,
                Status: x.Status,
                OverdueAmount: x.OverdueAmount,
                OverdueCount: x.OverdueCount,
                OldestOverdueDays: x.OldestOverdueDays,
                ExceedsGrace: x.OldestOverdueDays > graceDays);
        }).ToList();

        return Result.Success(new PagedResult<OverdueEnrollmentDto>(dtos, totalCount, page, pageSize));
    }
}

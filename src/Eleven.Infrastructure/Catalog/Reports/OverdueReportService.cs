using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Application.Reports.DTOs;
using Eleven.Application.Reports.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Catalog.Reports;

public sealed class OverdueReportService(
    ElevenDbContext dbContext,
    IDateTimeProvider dateTimeProvider,
    IOptions<AcademyOptions> academyOptions) : IOverdueReportService
{
    public async Task<Result<OverdueReportResponse>> GetOverdueReportAsync(
        OverdueReportQuery query,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        var today = AcademyDate.Today(
            dateTimeProvider.UtcNowOffset,
            academyOptions.Value.GetTimeZoneInfo());

        var baseQuery =
            from i in dbContext.Installments.AsNoTracking()
            join u in dbContext.Users.AsNoTracking() on i.Enrollment.StudentId equals u.Id
            where i.PaidAmount < i.Amount
                  && i.Status != InstallmentStatus.Waived
                  && i.DueDate < today
                  && !i.Enrollment.IsDeleted
                  && (i.Enrollment.Status == EnrollmentStatus.Active
                      || i.Enrollment.Status == EnrollmentStatus.Suspended)
            select new
            {
                InstallmentId = i.Id,
                i.EnrollmentId,
                SequenceNumber = i.Sequence,
                i.Enrollment.StudentId,
                u.FirstName,
                u.LastName,
                StudentEmail = u.Email,
                StudentPhone = u.PhoneNumber ?? u.Phone,
                i.Enrollment.CohortId,
                CohortCode = i.Enrollment.Cohort.Code,
                i.DueDate,
                i.Amount,
                i.PaidAmount,
                DaysOverdue = EF.Functions.DateDiffDay(i.DueDate, today)
            };

        if (query.CohortId.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.CohortId == query.CohortId.Value);
        }

        if (query.StudentId.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.StudentId == query.StudentId.Value);
        }

        if (query.MinDaysOverdue.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.DaysOverdue >= query.MinDaysOverdue.Value);
        }

        var totalCount = await baseQuery.CountAsync(cancellationToken);
        if (totalCount == 0)
        {
            return Result.Success(new OverdueReportResponse(0m, 0, page, pageSize, []));
        }

        var totalOverdueAmount = MoneyMath.Round2(
            await baseQuery.SumAsync(x => (decimal?)(x.Amount - x.PaidAmount), cancellationToken) ?? 0m);

        var rows = await baseQuery
            .OrderBy(x => x.DueDate)
            .ThenBy(x => x.InstallmentId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = rows.Select(x =>
        {
            var fullName = $"{x.FirstName} {x.LastName}".Trim();
            return new OverdueInstallmentItemDto(
                InstallmentId: x.InstallmentId,
                EnrollmentId: x.EnrollmentId,
                SequenceNumber: x.SequenceNumber,
                StudentId: x.StudentId,
                StudentName: string.IsNullOrWhiteSpace(fullName) ? null : fullName,
                StudentEmail: string.IsNullOrWhiteSpace(x.StudentEmail) ? null : x.StudentEmail,
                StudentPhone: string.IsNullOrWhiteSpace(x.StudentPhone) ? null : x.StudentPhone,
                CohortId: x.CohortId,
                CohortCode: x.CohortCode,
                DueDate: x.DueDate,
                Amount: MoneyMath.Round2(x.Amount),
                PaidAmount: MoneyMath.Round2(x.PaidAmount),
                RemainingAmount: MoneyMath.Round2(x.Amount - x.PaidAmount),
                DaysOverdue: x.DaysOverdue);
        }).ToList();

        return Result.Success(new OverdueReportResponse(
            TotalOverdueAmount: totalOverdueAmount,
            TotalCount: totalCount,
            Page: page,
            PageSize: pageSize,
            Items: items));
    }
}

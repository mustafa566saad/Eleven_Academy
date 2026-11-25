using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Application.Reports.DTOs;
using Eleven.Application.Reports.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using Eleven.Domain.Reports;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Catalog.Reports;

public sealed class AdminDashboardService(
    ElevenDbContext dbContext,
    IDateTimeProvider dateTimeProvider,
    IOptions<AcademyOptions> academyOptions,
    ILanguageContext languageContext) : IAdminDashboardService
{
    public async Task<Result<AdminDashboardResponse>> GetDashboardAsync(
        CancellationToken cancellationToken = default)
    {
        var today = AcademyDate.Today(
            dateTimeProvider.UtcNowOffset,
            academyOptions.Value.GetTimeZoneInfo());
        var lang = languageContext.Language;

        var activeStudentCount = await (
            from e in dbContext.Enrollments.AsNoTracking()
            join u in dbContext.Users.AsNoTracking() on e.StudentId equals u.Id
            where e.Status == EnrollmentStatus.Active
                  && !u.IsDeleted
                  && u.IsActive
            select e.StudentId
        ).Distinct().CountAsync(cancellationToken);

        var activeEnrollmentCount = await dbContext.Enrollments
            .AsNoTracking()
            .CountAsync(e => e.Status == EnrollmentStatus.Active, cancellationToken);

        var totalRevenueCollected = MoneyMath.Round2(
            await dbContext.Payments
                .AsNoTracking()
                .Where(p => p.Status == PaymentStatus.Completed && !p.Enrollment.IsDeleted)
                .SumAsync(p => (decimal?)p.Amount, cancellationToken) ?? 0m);

        var outstandingBalance = MoneyMath.Round2(
            await dbContext.Installments
                .AsNoTracking()
                .Where(i => i.PaidAmount < i.Amount
                            && i.Status != InstallmentStatus.Waived
                            && !i.Enrollment.IsDeleted
                            && (i.Enrollment.Status == EnrollmentStatus.Active
                                || i.Enrollment.Status == EnrollmentStatus.Suspended))
                .SumAsync(i => (decimal?)(i.Amount - i.PaidAmount), cancellationToken) ?? 0m);

        var overdueInstallmentCount = await dbContext.Installments
            .AsNoTracking()
            .CountAsync(i => i.PaidAmount < i.Amount
                             && i.Status != InstallmentStatus.Waived
                             && i.DueDate < today
                             && !i.Enrollment.IsDeleted
                             && (i.Enrollment.Status == EnrollmentStatus.Active
                                 || i.Enrollment.Status == EnrollmentStatus.Suspended),
                cancellationToken);

        var cohortRows = await dbContext.Cohorts
            .AsNoTracking()
            .Where(c => c.Status == CohortStatus.Open || c.Status == CohortStatus.InProgress)
            .Select(c => new
            {
                c.Id,
                c.Code,
                c.EnrolledCount,
                c.Capacity,
                PreferredTitle = c.Course!.Translations
                    .Where(t => t.LanguageCode == lang)
                    .Select(t => t.Title)
                    .FirstOrDefault(),
                FallbackTitle = c.Course!.Translations
                    .Where(t => t.LanguageCode == "ar")
                    .Select(t => t.Title)
                    .FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        var cohortFillRates = cohortRows
            .Select(c => new CohortFillRateDto(
                CohortId: c.Id,
                CohortCode: c.Code,
                CourseTitle: c.PreferredTitle ?? c.FallbackTitle ?? string.Empty,
                EnrolledCount: c.EnrolledCount,
                Capacity: c.Capacity,
                FillRatePercentage: CohortFillRateCalculator.CalculatePercentage(c.EnrolledCount, c.Capacity)))
            .OrderBy(c => c.FillRatePercentage is null)
            .ThenByDescending(c => c.FillRatePercentage)
            .ThenBy(c => c.CohortCode, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return Result.Success(new AdminDashboardResponse(
            ActiveStudentCount: activeStudentCount,
            ActiveEnrollmentCount: activeEnrollmentCount,
            TotalRevenueCollected: totalRevenueCollected,
            OutstandingBalance: outstandingBalance,
            OverdueInstallmentCount: overdueInstallmentCount,
            Currency: "EGP",
            CohortFillRates: cohortFillRates));
    }
}

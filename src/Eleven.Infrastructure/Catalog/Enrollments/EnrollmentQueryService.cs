using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Application.Enrollments.DTOs;
using Eleven.Application.Enrollments.Mappers;
using Eleven.Domain.Common;
using Eleven.Domain.Enrollments;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Catalog.Enrollments;

public class EnrollmentQueryService(
    ElevenDbContext dbContext,
    IDateTimeProvider dateTimeProvider,
    IOptions<AcademyOptions> academyOptions) : IEnrollmentQueryService
{
    public async Task<Result<PagedResult<AdminEnrollmentSummaryDto>>> GetAdminEnrollmentsAsync(
        Guid? studentId,
        Guid? cohortId,
        EnrollmentStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = dbContext.Enrollments.AsNoTracking();

        if (studentId.HasValue)
        {
            query = query.Where(e => e.StudentId == studentId.Value);
        }

        if (cohortId.HasValue)
        {
            query = query.Where(e => e.CohortId == cohortId.Value);
        }

        if (status.HasValue)
        {
            query = query.Where(e => e.Status == status.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        if (totalCount == 0)
        {
            return Result.Success(PagedResult<AdminEnrollmentSummaryDto>.Empty(page, pageSize));
        }

        var enrollments = await query
            .Include(e => e.Cohort)
            .Include(e => e.Plan)
            .Include(e => e.Installments)
            .OrderByDescending(e => e.EnrolledAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var studentIds = enrollments.Select(e => e.StudentId).Distinct().ToList();
        var users = await dbContext.Users
            .AsNoTracking()
            .Where(u => studentIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, cancellationToken);

        var now = dateTimeProvider.UtcNowOffset;
        var tz = academyOptions.Value.GetTimeZoneInfo();
        var today = AcademyDate.Today(now, tz);

        var items = enrollments.Select(e =>
        {
            var states = e.Installments
                .Select(i => new InstallmentState(i.Id, i.Sequence, i.DueDate, i.Amount, i.PaidAmount, i.Status))
                .ToList();

            var balance = BalanceCalculator.Calculate(states, today);

            users.TryGetValue(e.StudentId, out var user);
            var studentName = user != null ? $"{user.FirstName} {user.LastName}".Trim() : null;
            var studentEmail = user?.Email;

            return new AdminEnrollmentSummaryDto(
                Id: e.Id,
                StudentId: e.StudentId,
                StudentName: string.IsNullOrWhiteSpace(studentName) ? null : studentName,
                StudentEmail: studentEmail,
                CohortId: e.CohortId,
                CohortCode: e.Cohort?.Code,
                PlanId: e.PlanId,
                PlanName: e.Plan?.Name,
                Status: e.Status,
                TotalAmount: balance.TotalAmount,
                PaidAmount: balance.PaidAmount,
                Outstanding: balance.Outstanding,
                EnrolledAt: e.EnrolledAt);
        }).ToList();

        return Result.Success(new PagedResult<AdminEnrollmentSummaryDto>(items, totalCount, page, pageSize));
    }

    public async Task<Result<EnrollmentDetailDto>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var enrollment = await dbContext.Enrollments
            .AsNoTracking()
            .Include(e => e.Installments)
            .FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

        if (enrollment is null)
        {
            return Result.Failure<EnrollmentDetailDto>(
                Error.NotFound("Enrollment.NotFound", $"Enrollment with ID '{id}' was not found."));
        }

        var now = dateTimeProvider.UtcNowOffset;
        var tz = academyOptions.Value.GetTimeZoneInfo();
        var today = AcademyDate.Today(now, tz);

        return Result.Success(EnrollmentMapper.ToDetailDto(enrollment, today));
    }

    public async Task<Result<EnrollmentInstallmentsDto>> GetInstallmentsAsync(
        Guid enrollmentId,
        CancellationToken cancellationToken = default)
    {
        var enrollment = await dbContext.Enrollments
            .AsNoTracking()
            .Include(e => e.Installments)
            .FirstOrDefaultAsync(e => e.Id == enrollmentId, cancellationToken);

        if (enrollment is null)
        {
            return Result.Failure<EnrollmentInstallmentsDto>(
                Error.NotFound("Enrollment.NotFound", $"Enrollment with ID '{enrollmentId}' was not found."));
        }

        var now = dateTimeProvider.UtcNowOffset;
        var tz = academyOptions.Value.GetTimeZoneInfo();
        var today = AcademyDate.Today(now, tz);

        var states = enrollment.Installments
            .OrderBy(i => i.Sequence)
            .Select(i => new InstallmentState(i.Id, i.Sequence, i.DueDate, i.Amount, i.PaidAmount, i.Status))
            .ToList();

        var balance = BalanceCalculator.Calculate(states, today);

        var items = enrollment.Installments
            .OrderBy(i => i.Sequence)
            .Select(i =>
            {
                var state = new InstallmentState(i.Id, i.Sequence, i.DueDate, i.Amount, i.PaidAmount, i.Status);
                var effectiveStatus = InstallmentRules.EffectiveStatus(state, today);
                var remaining = Math.Max(0m, i.Amount - i.PaidAmount);

                return new InstallmentItemDto(
                    Id: i.Id,
                    Sequence: i.Sequence,
                    DueDate: i.DueDate,
                    Amount: i.Amount,
                    PaidAmount: i.PaidAmount,
                    Remaining: remaining,
                    Status: i.Status,
                    EffectiveStatus: effectiveStatus);
            })
            .ToList();

        return Result.Success(new EnrollmentInstallmentsDto(enrollment.Id, balance, items));
    }
}

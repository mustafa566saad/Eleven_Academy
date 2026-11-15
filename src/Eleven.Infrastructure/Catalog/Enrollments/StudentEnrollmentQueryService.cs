using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Application.Me.Enrollments.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Enrollments;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Catalog.Enrollments;

public class StudentEnrollmentQueryService(
    ElevenDbContext dbContext,
    ICurrentUserService currentUserService,
    IDateTimeProvider dateTimeProvider,
    IOptions<AcademyOptions> academyOptions) : IStudentEnrollmentQueryService
{
    public async Task<Result<IReadOnlyList<StudentEnrollmentDto>>> GetMyEnrollmentsAsync(
        CancellationToken cancellationToken = default)
    {
        var studentId = currentUserService.UserId;
        if (!studentId.HasValue)
        {
            return Result.Failure<IReadOnlyList<StudentEnrollmentDto>>(
                Error.Unauthorized("Auth.Unauthorized", "User is not authenticated."));
        }

        var enrollments = await dbContext.Enrollments
            .AsNoTracking()
            .Where(e => e.StudentId == studentId.Value)
            .Include(e => e.Cohort)
            .Include(e => e.Plan)
            .Include(e => e.Installments)
            .OrderByDescending(e => e.EnrolledAt)
            .ToListAsync(cancellationToken);

        if (enrollments.Count == 0)
        {
            return Result.Success<IReadOnlyList<StudentEnrollmentDto>>(Array.Empty<StudentEnrollmentDto>());
        }

        var now = dateTimeProvider.UtcNowOffset;
        var tz = academyOptions.Value.GetTimeZoneInfo();
        var today = AcademyDate.Today(now, tz);

        var items = enrollments.Select(e =>
        {
            var states = e.Installments
                .Select(i => new InstallmentState(i.Id, i.Sequence, i.DueDate, i.Amount, i.PaidAmount, i.Status))
                .ToList();

            var balance = BalanceCalculator.Calculate(states, today);

            return new StudentEnrollmentDto(
                Id: e.Id,
                CohortId: e.CohortId,
                CohortCode: e.Cohort?.Code,
                CourseId: e.Cohort?.CourseId ?? Guid.Empty,
                PlanId: e.PlanId,
                PlanName: e.Plan?.Name,
                Status: e.Status,
                TotalAmount: balance.TotalAmount,
                PaidAmount: balance.PaidAmount,
                Outstanding: balance.Outstanding,
                EnrolledAt: e.EnrolledAt);
        }).ToList();

        return Result.Success<IReadOnlyList<StudentEnrollmentDto>>(items);
    }

    public async Task<Result<StudentEnrollmentInstallmentsDto>> GetMyEnrollmentInstallmentsAsync(
        Guid enrollmentId,
        CancellationToken cancellationToken = default)
    {
        var studentId = currentUserService.UserId;
        if (!studentId.HasValue)
        {
            return Result.Failure<StudentEnrollmentInstallmentsDto>(
                Error.Unauthorized("Auth.Unauthorized", "User is not authenticated."));
        }

        var enrollment = await dbContext.Enrollments
            .AsNoTracking()
            .Include(e => e.Installments)
            .FirstOrDefaultAsync(e => e.Id == enrollmentId && e.StudentId == studentId.Value, cancellationToken);

        if (enrollment is null)
        {
            return Result.Failure<StudentEnrollmentInstallmentsDto>(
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

                return new StudentInstallmentDto(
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

        return Result.Success(new StudentEnrollmentInstallmentsDto(enrollment.Id, balance, items));
    }

    public async Task<Result<PagedResult<StudentPaymentDto>>> GetMyPaymentsAsync(
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var studentId = currentUserService.UserId;
        if (!studentId.HasValue)
        {
            return Result.Failure<PagedResult<StudentPaymentDto>>(
                Error.Unauthorized("Auth.Unauthorized", "User is not authenticated."));
        }

        var query = dbContext.Payments
            .AsNoTracking()
            .Where(p => p.Enrollment.StudentId == studentId.Value);

        var totalCount = await query.CountAsync(cancellationToken);
        if (totalCount == 0)
        {
            return Result.Success(PagedResult<StudentPaymentDto>.Empty(page, pageSize));
        }

        var payments = await query
            .Include(p => p.Allocations)
            .OrderByDescending(p => p.ReceivedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = payments.Select(p => new StudentPaymentDto(
            Id: p.Id,
            EnrollmentId: p.EnrollmentId,
            Amount: p.Amount,
            Method: p.Method,
            Status: p.Status,
            ReceivedAt: p.ReceivedAt,
            RefundedAt: p.RefundedAt,
            Allocations: p.Allocations.Select(a => new StudentPaymentAllocationDto(
                InstallmentId: a.InstallmentId,
                Amount: a.Amount)).ToList()
        )).ToList();

        return Result.Success(new PagedResult<StudentPaymentDto>(items, totalCount, page, pageSize));
    }
}

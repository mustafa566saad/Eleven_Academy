using Eleven.Application.Enrollments.DTOs;
using Eleven.Domain.Entities;
using Eleven.Domain.Enrollments;

namespace Eleven.Application.Enrollments.Mappers;

public static class EnrollmentMapper
{
    public static EnrollmentDetailDto ToDetailDto(Enrollment enrollment, DateOnly today)
    {
        var installmentDtos = enrollment.Installments
            .OrderBy(i => i.Sequence)
            .Select(i => new InstallmentDetailDto(
                i.Id,
                i.Sequence,
                i.DueDate,
                i.Amount,
                i.PaidAmount,
                i.Status))
            .ToList();

        var states = enrollment.Installments
            .Select(i => new InstallmentState(i.Id, i.Sequence, i.DueDate, i.Amount, i.PaidAmount, i.Status))
            .ToList();

        var balance = BalanceCalculator.Calculate(states, today);

        return new EnrollmentDetailDto(
            enrollment.Id,
            enrollment.StudentId,
            enrollment.CohortId,
            enrollment.PlanId,
            enrollment.Status,
            enrollment.SnapshotPriceData,
            enrollment.EnrolledAt,
            enrollment.CancelledAt,
            enrollment.Notes,
            balance.TotalAmount,
            balance.PaidAmount,
            balance.Outstanding,
            installmentDtos);
    }
}


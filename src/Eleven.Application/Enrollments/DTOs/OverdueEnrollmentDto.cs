using Eleven.Domain.Enrollments;

namespace Eleven.Application.Enrollments.DTOs;

public record OverdueEnrollmentDto(
    Guid EnrollmentId,
    Guid StudentId,
    string? StudentName,
    string? StudentPhone,
    Guid CohortId,
    string? CohortCode,
    string? CourseName,
    EnrollmentStatus Status,
    decimal OverdueAmount,
    int OverdueCount,
    int OldestOverdueDays,
    bool ExceedsGrace)
{
    public string? CohortName => CohortCode;
}

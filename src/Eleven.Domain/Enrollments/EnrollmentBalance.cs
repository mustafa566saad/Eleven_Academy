namespace Eleven.Domain.Enrollments;

public record EnrollmentBalance(
    decimal TotalAmount,
    decimal PaidAmount,
    decimal Outstanding,
    decimal OverdueAmount,
    int OverdueCount);

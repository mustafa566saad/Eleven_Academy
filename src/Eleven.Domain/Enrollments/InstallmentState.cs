namespace Eleven.Domain.Enrollments;

public record InstallmentState(
    Guid Id,
    int Sequence,
    DateOnly DueDate,
    decimal Amount,
    decimal PaidAmount,
    InstallmentStatus Status);

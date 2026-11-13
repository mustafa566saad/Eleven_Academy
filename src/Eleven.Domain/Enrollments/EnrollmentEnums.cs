namespace Eleven.Domain.Enrollments;

public enum EnrollmentStatus
{
    Active,
    Suspended,
    Completed,
    Cancelled
}

public enum InstallmentStatus
{
    Pending,
    Paid,
    Overdue,
    Waived
}

public enum PaymentStatus
{
    Completed,
    Refunded
}

public enum PaymentMethod
{
    Cash,
    Gateway
}


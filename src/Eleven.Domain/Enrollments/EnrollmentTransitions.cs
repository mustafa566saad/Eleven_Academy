using Eleven.Domain.Common;

namespace Eleven.Domain.Enrollments;

public enum EnrollmentAction
{
    Suspend,
    Reactivate,
    Complete,
    Cancel
}

public static class EnrollmentTransitions
{
    public static Result<EnrollmentStatus> Apply(EnrollmentStatus currentStatus, EnrollmentAction action)
    {
        return (currentStatus, action) switch
        {
            (EnrollmentStatus.Active, EnrollmentAction.Suspend) => Result<EnrollmentStatus>.Success(EnrollmentStatus.Suspended),
            (EnrollmentStatus.Active, EnrollmentAction.Complete) => Result<EnrollmentStatus>.Success(EnrollmentStatus.Completed),
            (EnrollmentStatus.Active, EnrollmentAction.Cancel) => Result<EnrollmentStatus>.Success(EnrollmentStatus.Cancelled),

            (EnrollmentStatus.Suspended, EnrollmentAction.Reactivate) => Result<EnrollmentStatus>.Success(EnrollmentStatus.Active),
            (EnrollmentStatus.Suspended, EnrollmentAction.Cancel) => Result<EnrollmentStatus>.Success(EnrollmentStatus.Cancelled),

            _ => Result<EnrollmentStatus>.Failure(
                Error.Conflict("Enrollment.InvalidTransition", $"Cannot transition enrollment from status '{currentStatus}' via action '{action}'."))
        };
    }
}

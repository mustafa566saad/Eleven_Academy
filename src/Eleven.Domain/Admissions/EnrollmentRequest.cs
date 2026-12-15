using Eleven.Domain.Entities;
using Eleven.Domain.Pricing;

namespace Eleven.Domain.Admissions;

public enum EnrollmentRequestStatus { Pending, Approved, Rejected, Waitlisted, Cancelled, Expired, Enrolled }
public enum RequestKind { Course, Package, Trial }

public class EnrollmentRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public long Number { get; set; }
    public Guid StudentId { get; set; }
    public Guid CohortId { get; set; }
    public Guid CourseId { get; set; }
    public Guid? PlanId { get; set; }
    public Guid? PackageId { get; set; }
    public RequestKind Kind { get; set; }
    public EnrollmentRequestStatus Status { get; private set; }
    public string? StudentNotes { get; set; }
    public string? AdminNotes { get; set; }
    public string? Reason { get; set; }
    public string ClientRequestId { get; set; } = "";
    public string PayloadHash { get; set; } = "";
    public string QuoteJson { get; set; } = "";
    public bool NeedsConfirmation { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public Guid? ReviewerId { get; set; }
    public DateTimeOffset? WaitlistedAt { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public DateTimeOffset? Deadline { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public bool ReminderSent { get; set; }
    public byte[] RowVersion { get; set; } = [];
    public List<RequestSeat> Seats { get; set; } = [];
    public List<RequestEvent> History { get; set; } = [];
    public List<RequestReceipt> Receipts { get; set; } = [];
    public List<DiscountRedemption> Uses { get; set; } = [];

    public bool CanMove(EnrollmentRequestStatus next) => Status switch
    {
        EnrollmentRequestStatus.Pending => next is EnrollmentRequestStatus.Approved or EnrollmentRequestStatus.Waitlisted
            or EnrollmentRequestStatus.Rejected or EnrollmentRequestStatus.Cancelled,
        EnrollmentRequestStatus.Waitlisted => next is EnrollmentRequestStatus.Approved or EnrollmentRequestStatus.Rejected
            or EnrollmentRequestStatus.Cancelled,
        EnrollmentRequestStatus.Approved => next is EnrollmentRequestStatus.Enrolled or EnrollmentRequestStatus.Expired
            or EnrollmentRequestStatus.Cancelled,
        _ => false
    };

    public bool Move(EnrollmentRequestStatus next, DateTimeOffset now, Guid? actor, string? reason = null, string? notes = null)
    {
        if (!CanMove(next) || (next == EnrollmentRequestStatus.Rejected && string.IsNullOrWhiteSpace(reason)))
            return false;

        History.Add(new() { Previous = Status, Status = next, At = now, Actor = actor, Reason = reason, Notes = notes });
        Status = next;
        UpdatedAt = now;
        Reason = reason;
        AdminNotes = notes ?? AdminNotes;
        if (next == EnrollmentRequestStatus.Waitlisted) WaitlistedAt = now;
        if (next == EnrollmentRequestStatus.Approved) ApprovedAt = now;
        if (next == EnrollmentRequestStatus.Cancelled) CancelledAt = now;
        foreach (var seat in Seats)
            seat.Open = next is EnrollmentRequestStatus.Approved or EnrollmentRequestStatus.Waitlisted;
        if (next is EnrollmentRequestStatus.Cancelled or EnrollmentRequestStatus.Expired)
        {
            foreach (var use in Uses.Where(x => x.Status == RedemptionStatus.Reserved))
            {
                use.Status = RedemptionStatus.Released;
                use.ReleasedAt = now;
            }
            foreach (var receipt in Receipts) receipt.ReturnDue = true;
        }
        return true;
    }
}

public class RequestSeat
{
    public Guid RequestId { get; set; }
    public EnrollmentRequest Request { get; set; } = null!;
    public Guid CohortId { get; set; }
    public Guid StudentId { get; set; }
    public bool Open { get; set; } = true;
    public Guid? EnrollmentId { get; set; }
}

public class RequestEvent
{
    public Guid Id { get; set; }
    public Guid RequestId { get; set; }
    public EnrollmentRequestStatus? Previous { get; set; }
    public EnrollmentRequestStatus Status { get; set; }
    public DateTimeOffset At { get; set; }
    public Guid? Actor { get; set; }
    public string? Reason { get; set; }
    public string? Notes { get; set; }
}

public class RequestReceipt
{
    public Guid Id { get; set; }
    public Guid RequestId { get; set; }
    public string ClientRequestId { get; set; } = "";
    public decimal Amount { get; set; }
    public DateTimeOffset At { get; set; }
    public Guid ReceivedBy { get; set; }
    public string? Notes { get; set; }
    public Guid? PaymentId { get; set; }
    public bool ReturnDue { get; set; }
    public DateTimeOffset? ReturnedAt { get; set; }
    public Guid? ReturnedBy { get; set; }
}

public class AdmissionEmail
{
    public Guid NotificationId { get; set; }
    public Notification Notification { get; set; } = null!;
    public DateTimeOffset? SentAt { get; set; }
    public DateTimeOffset? RetryAt { get; set; }
}

public class AdmissionOperation
{
    public Guid ActorId { get; set; }
    public string Key { get; set; } = "";
    public string Hash { get; set; } = "";
    public string Response { get; set; } = "";
}

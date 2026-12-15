using Eleven.Domain.Admissions;
using Eleven.Domain.Entities;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Pricing;

namespace Eleven.Application.Admissions.DTOs;

public record Selection(Guid CohortId, Guid? PlanId = null, Guid? PackageId = null,
    string[]? CouponCodes = null, Guid[]? AdditionalCohortIds = null);
public record Submission(Guid CohortId, string ClientRequestId, Guid? PlanId = null, Guid? PackageId = null,
    string[]? CouponCodes = null, Guid[]? AdditionalCohortIds = null, string? QuoteReference = null,
    string? StudentNotes = null, bool JoinWaitlistIfFull = false)
{
    public Selection Selection() => new(CohortId, PlanId, PackageId, CouponCodes, AdditionalCohortIds);
}
public record Decision(string ClientRequestId, string? Reason = null, string? AdminNotes = null, string? Version = null);
public record Cancellation(string ClientRequestId, string? Reason = null);
public record AdmissionPayment(decimal Amount, string ClientRequestId, string? Notes = null);
public record CashReturn(string ClientRequestId);
public record TrialSetting([property: System.Text.Json.Serialization.JsonRequired] bool IsTrial);
public record Quote(Selection Selection, RequestKind Kind, decimal OriginalAmount, decimal Subtotal, decimal DiscountTotal,
    decimal Total, string Currency, PricingPlanType? PlanType, IReadOnlyList<AppliedDiscount> Applied,
    IReadOnlyList<decimal> Installments, IReadOnlyList<ScheduleItem> Schedule, decimal ActivationAmount,
    string QuoteReference, bool RecheckAtApproval = true);

public record PublicEvent(EnrollmentRequestStatus? Previous, EnrollmentRequestStatus Status, DateTimeOffset At, string? Reason);
public record PrivateEvent(PublicEvent Event, Guid? Actor, string? AdminNotes);
public record SeatDto(Guid CohortId, Guid CourseId, string Code, string Title, string[] Instructors, Guid? EnrollmentId);
public record RequestSummary(Guid Id, string RequestNumber, EnrollmentRequestStatus Status, Guid CourseId, Guid CohortId,
    RequestKind Kind, DateTimeOffset CreatedAt, DateTimeOffset? Deadline, bool NeedsConfirmation, decimal Total);
public record RequestDetail(RequestSummary Request, Quote Quote, SeatDto[] Seats, string? StudentNotes,
    string? Reason, DateTimeOffset UpdatedAt, DateTimeOffset? ReviewedAt, DateTimeOffset? ApprovedAt,
    DateTimeOffset? CancelledAt, decimal Received, decimal AmountDue, decimal ReturnDue, bool CanCancel,
    bool CanReconfirm, PublicEvent[] History, string Version);
public record ReceiptDto(Guid Id, decimal Amount, DateTimeOffset At, Guid ReceivedBy, string? Notes,
    Guid? PaymentId, bool ReturnDue, DateTimeOffset? ReturnedAt, Guid? ReturnedBy);
public record CouponUse(Guid DiscountId, string? Code, RedemptionStatus Status, decimal? Savings, DateTimeOffset? ReservedUntil);
public record AdminDetail(RequestDetail Detail, Guid StudentId, string StudentName, string? Email,
    string? AdminNotes, Guid? ReviewerId, int? WaitlistPosition, PrivateEvent[] History, CouponUse[] Uses, ReceiptDto[] Receipts);
public record AdminRow(RequestSummary Request, Guid StudentId, string StudentName, string? Email, int? WaitlistPosition);
public record AdmissionsFilter(EnrollmentRequestStatus? Status = null, string? StudentName = null, string? Email = null,
    string? RequestNumber = null, Guid? CourseId = null, Guid? CohortId = null, string? PromoCode = null,
    DateTimeOffset? From = null, DateTimeOffset? To = null, string Sort = "newest", int Page = 1, int PageSize = 10);
public record AdmissionsStats(int Total, int Pending, int Approved, int Rejected, int Waitlisted,
    int Cancelled, int Expired, int Enrolled, decimal ConversionRate);
public record Meeting(Guid Id, string Title, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string? Room);
public record AvailableCohort(Guid Id, Guid CourseId, string Code, DateOnly StartDate, DateOnly EndDate,
    string? Location, string[] Instructors, Meeting[] Schedule, int? Capacity, int? AvailableSeats, bool IsFull,
    bool CanWaitlist, bool IsTrial);
public record PublicPlan(Guid Id, Guid CourseId, string Name, PricingPlanType Type, decimal Price,
    decimal? DiscountedPrice, int InstallmentsCount, IReadOnlyList<decimal> Installments, string Currency);
public record PublicPackage(Guid Id, string Name, string Description, decimal Price, string Currency, Guid[] CourseIds);

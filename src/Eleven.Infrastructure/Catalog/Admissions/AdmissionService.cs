using Submission = Eleven.Application.Admissions.DTOs.Submission;
using Eleven.Application.Admissions;
using Eleven.Application.Admissions.DTOs;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Domain.Admissions;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using System.Text.Json;
using Status = Eleven.Domain.Admissions.EnrollmentRequestStatus;
using Eleven.Infrastructure.Catalog.Payments;
using FluentValidation;
using Microsoft.Extensions.Configuration;
using System.Security.Cryptography;

namespace Eleven.Infrastructure.Catalog.Admissions;

public sealed partial class AdmissionService(ElevenDbContext db, ICurrentUserService current, IDateTimeProvider clock,
    IOptions<AcademyOptions> academy, IConfiguration config, ILanguageContext language, IPricingInputBuilder pricing,
    ICohortSeatService seats, IValidator<Selection> selectionValidator, IValidator<Submission> submissionValidator,
    IValidator<Decision> decisionValidator, IValidator<AdmissionPayment> paymentValidator) : IAdmissions
{
    private Guid Actor => current.UserId.GetValueOrDefault();
    private static Error Missing => Error.NotFound("Admission.NotFound", "");
    private static Error Invalid => Error.Conflict("Admission.Transition", "");
    private static Error Changed => Error.Conflict("Admission.QuoteChanged", "quoteReference");
    private static string Hash(object value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
    private static Quote Accepted(EnrollmentRequest r) => JsonSerializer.Deserialize<Quote>(r.QuoteJson)!;
    private static Guid[] Ids(Selection s) => [s.CohortId, .. s.AdditionalCohortIds ?? []];

    private IQueryable<EnrollmentRequest> Requests => db.EnrollmentRequests
        .Include(x => x.Seats).Include(x => x.History.OrderBy(h => EF.Property<long>(h, "Sequence")))
        .Include(x => x.Receipts).Include(x => x.Uses).AsSplitQuery();

    private Task<Result<T>> Execute<T>(string key, object payload, Func<DateTimeOffset, Task<Result<T>>> operation, CancellationToken ct)
        => db.WriteAsync<T>(async () =>
    {
        var validation = decisionValidator.Validate(new Decision(key));
        if (!validation.IsValid) return Error.Validation("Admission.Invalid", "clientRequestId");
        var hash = Hash(payload);
        var actor = Actor;
        if (actor == Guid.Empty || !await db.Users.AnyAsync(u => u.Id == actor && u.IsActive, ct))
            return Error.Forbidden("Admission.Student", "");
        var previous = await db.Set<AdmissionOperation>().FindAsync([actor, key], ct);
        if (previous != null)
            return previous.Hash == hash ? Result.Success(JsonSerializer.Deserialize<T>(previous.Response)!)
                : Error.Conflict("Admission.Idempotency", "");
        var now = clock.UtcNowOffset;
        var result = await operation(now);
        if (result.IsSuccess)
            db.Add(new AdmissionOperation { ActorId = actor, Key = key, Hash = hash, Response = JsonSerializer.Serialize(result.Value) });
        return result;
    }, ct);

    public Task<Result<Quote>> Preview(Selection input, CancellationToken ct) =>
        Calculate(input, Actor, clock.UtcNowOffset, null, ct);

    private async Task<Result<Quote>> Calculate(Selection s, Guid student, DateTimeOffset now, DateOnly? anchor, CancellationToken ct)
    {
        var valid = selectionValidator.Validate(s);
        if (!valid.IsValid) return Error.Validation("Admission.Invalid", valid.Errors[0].PropertyName);
        if (!await db.ActiveStudents().ContainsAsync(student, ct)) return Error.Forbidden("Admission.Student", "");
        var ids = Ids(s);
        var today = AcademyDate.Today(now, academy.Value.GetTimeZoneInfo());
        var cohorts = await db.Cohorts.AsNoTracking().Where(x => ids.Contains(x.Id) && x.Status == CohortStatus.Open &&
            x.Course!.IsPublished && x.EndDate >= today).ToListAsync(ct);
        if (cohorts.Count != ids.Length) return Error.Validation("Cohort.NotOpen", "cohortId");
        var cohort = cohorts.Single(x => x.Id == s.CohortId);
        if (await db.Enrollments.AnyAsync(e => ids.Contains(e.CohortId) && e.StudentId == student &&
            e.Status != EnrollmentStatus.Cancelled, ct)) return Error.Conflict("Enrollment.AlreadyEnrolled", "");

        var kind = cohort.IsTrial ? RequestKind.Trial : s.PackageId.HasValue ? RequestKind.Package : RequestKind.Course;
        Quote quote;
        if (cohort.IsTrial)
        {
            if (ids.Length != 1 || s.PlanId != null || s.PackageId != null || s.CouponCodes?.Length > 0)
                return Error.Validation("Admission.Trial", "cohortId");
            quote = new(new(s.CohortId), kind, 0, 0, 0, 0, "EGP", null, [], [], [], 0, "");
        }
        else
        {
            var plan = await db.PricingPlans.AsNoTracking().SingleOrDefaultAsync(x => x.Id == s.PlanId && x.CourseId == cohort.CourseId, ct);
            if (plan == null) return Error.Validation("PricingPlan.Mismatch", "planId");
            s = s with { CouponCodes = (s.CouponCodes ?? []).Select(x => x.Trim().ToUpperInvariant()).Order().ToArray(),
                AdditionalCohortIds = (s.AdditionalCohortIds ?? []).Order().ToArray() };
            var result = await pricing.CalculateAsync(plan, student, s.CouponCodes, now, ct, cohort.Id, s.PackageId, s.AdditionalCohortIds);
            if (result.IsFailure) return result.Error;
            var b = result.Value;
            var amounts = b.Installments.Where(x => x > 0).ToArray();
            var schedule = InstallmentScheduleGenerator.Generate(amounts, anchor ?? today);
            quote = new(s, kind, s.PackageId == null ? plan.Price : b.Subtotal, b.Subtotal, b.DiscountTotal, b.Total,
                b.Currency, b.PlanType, b.Applied, amounts, schedule, amounts.FirstOrDefault(), "");
        }
        return quote with { QuoteReference = Hash(new { student, quote, courses = cohorts.OrderBy(x => x.Id).Select(x => x.CourseId) }) };
    }

    private async Task<bool> Full(Guid[] ids, DateTimeOffset now, CancellationToken ct) =>
        await db.Cohorts.AnyAsync(c => ids.Contains(c.Id) && c.Capacity != null && c.EnrolledCount +
            db.RequestSeats.Count(x => x.CohortId == c.Id && x.Request.Status == Status.Approved &&
                x.Request.Deadline > now) >= c.Capacity, ct);

    public Task<Result<RequestDetail>> Submit(Submission input, Guid? reconfirm, CancellationToken ct) =>
        Execute<RequestDetail>(input.ClientRequestId, new { input, reconfirm }, async now =>
    {
        var valid = submissionValidator.Validate(input);
        if (!valid.IsValid) return Error.Validation("Admission.Invalid", valid.Errors[0].PropertyName);
        var selected = input.Selection();
        var ids = Ids(selected);
        var result = await Calculate(selected, Actor, now, null, ct);
        if (result.IsFailure) return result.Error;
        var quote = result.Value;
        if (quote.Kind != RequestKind.Trial && quote.QuoteReference != input.QuoteReference) return Changed;
        EnrollmentRequest r;
        if (reconfirm.HasValue)
        {
            var existing = await Requests.SingleOrDefaultAsync(x => x.Id == reconfirm && x.StudentId == Actor, ct);
            if (existing == null) return Missing;
            if (!existing.CanMove(Status.Approved) || existing.CohortId != input.CohortId ||
                !ids.ToHashSet().SetEquals(existing.Seats.Select(x => x.CohortId))) return Invalid;
            r = existing;
            r.History.Add(new() { At = now, Actor = Actor, Previous = r.Status, Status = r.Status });
        }
        else
        {
            var expired = await Requests.Where(x => x.StudentId == Actor && x.Status == Status.Approved &&
                x.Deadline <= now && x.Seats.Any(s => ids.Contains(s.CohortId))).ToListAsync(ct);
            foreach (var stale in expired) await Expire(stale, now, ct);
            if (expired.Count > 0) await db.SaveChangesAsync(ct);
            if (await db.RequestSeats.AnyAsync(x => x.Open && x.StudentId == Actor && ids.Contains(x.CohortId), ct))
                return Error.Conflict("Admission.Duplicate", "");
            var full = await Full(ids, now, ct);
            if (full && !input.JoinWaitlistIfFull) return Error.Conflict("Cohort.AtCapacity", "");
            r = new EnrollmentRequest
            {
                StudentId = Actor, CohortId = selected.CohortId, Kind = quote.Kind,
                CourseId = await db.Cohorts.Where(c => c.Id == selected.CohortId).Select(c => c.CourseId).SingleAsync(ct),
                CreatedAt = now, ClientRequestId = input.ClientRequestId, PayloadHash = Hash(input),
                Seats = ids.Select(id => new RequestSeat { CohortId = id, StudentId = Actor }).ToList(),
                History = [new() { At = now, Actor = Actor }]
            };
            db.Add(r);
            await Notify(r, "Submitted", now, ct);
            await Notify(r, "Review", now, ct, true);
            if (full)
            {
                r.Move(Status.Waitlisted, now, Actor);
                await Notify(r, "Waitlisted", now, ct);
            }
        }
        r.UpdatedAt = now;
        r.PlanId = selected.PlanId;
        r.PackageId = selected.PackageId;
        r.StudentNotes = input.StudentNotes ?? r.StudentNotes;
        r.NeedsConfirmation = false;
        r.QuoteJson = JsonSerializer.Serialize(quote);
        await db.SaveChangesAsync(ct);
        return await StudentView(r, ct);
    }, ct);

    public Task<Result<RequestDetail>> Cancel(Guid id, Cancellation input, CancellationToken ct) =>
        Execute<RequestDetail>(input.ClientRequestId, new { cancel = id, input }, async now =>
        {
            var r = await Requests.SingleOrDefaultAsync(x => x.Id == id && x.StudentId == Actor, ct);
            if (r == null) return Missing;
            var error = await Review(r, Status.Cancelled, new(input.ClientRequestId, input.Reason), now, true, ct);
            if (error != null) return error;
            await db.SaveChangesAsync(ct);
            return await StudentView(r, ct);
        }, ct);

    public async Task<Result<AdminDetail>> Decide(Guid id, Status next, Decision input, CancellationToken ct)
    {
        // Persist a single action-required notification even though approval itself returns 409.
        string? staleVersion = null;
        var result = await Execute<AdminDetail>(input.ClientRequestId, new { id, next, input }, async now =>
        {
            var r = await Requests.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (r == null) return Missing;
            staleVersion = Convert.ToBase64String(r.RowVersion);
            var error = await Review(r, next, input, now, false, ct);
            if (error != null) return error;
            await db.SaveChangesAsync(ct);
            return await AdminView(r, ct);
        }, ct);
        if (result.IsFailure && result.Error == Changed)
            await db.WriteAsync<bool>(async () =>
            {
                var r = await db.EnrollmentRequests.SingleAsync(x => x.Id == id, ct);
                if (r.CanMove(Status.Approved) && !r.NeedsConfirmation && staleVersion == Convert.ToBase64String(r.RowVersion))
                {
                    r.NeedsConfirmation = true;
                    r.UpdatedAt = clock.UtcNowOffset;
                    await Notify(r, "Changed", r.UpdatedAt, ct);
                }
                return true;
            }, ct);
        return result;
    }

    private async Task<Error?> Review(EnrollmentRequest r, Status next, Decision input, DateTimeOffset now,
        bool student, CancellationToken ct)
    {
        var validation = decisionValidator.Validate(input);
        if (!validation.IsValid) return Error.Validation("Admission.Invalid", validation.Errors[0].PropertyName);
        if (input.Version != null && input.Version != Convert.ToBase64String(r.RowVersion)) return Error.Conflict("Admission.Stale", "");
        if (next == Status.Rejected && string.IsNullOrWhiteSpace(input.Reason)) return Error.Validation("Admission.Reason", "reason");
        if (!r.CanMove(next)) return Invalid;
        var held = r.Status == Status.Approved;
        if (held && r.Deadline <= now) return Error.Conflict("Admission.Expired", "");
        if (next == Status.Approved)
        {
            var quote = Accepted(r);
            var ids = Ids(quote.Selection);
            if (await Full(ids, now, ct)) return Error.Conflict("Cohort.AtCapacity", "");
            if (await Earlier(r).AnyAsync(ct)) return Error.Conflict("Admission.Queue", "");
            var fresh = await Calculate(quote.Selection, r.StudentId, now, quote.Schedule.FirstOrDefault()?.DueDate, ct);
            if (fresh.IsFailure && fresh.Error.Code is "Cohort.NotOpen" or "Enrollment.AlreadyEnrolled" or "Admission.Student")
                return fresh.Error;
            if (r.NeedsConfirmation || fresh.IsFailure || fresh.Value.QuoteReference != quote.QuoteReference) return Changed;
            r.Deadline = now.AddHours(Math.Clamp(config.GetValue("Admissions:HoldHours", 48), 1, 8760));
            foreach (var item in quote.Applied)
                r.Uses.Add(new DiscountRedemption { Id = Guid.Empty, DiscountId = item.Id, StudentId = r.StudentId,
                    ReservedUntil = r.Deadline, Status = RedemptionStatus.Reserved, Code = item.Code, Savings = item.AmountOff,
                    AppliedAt = now, RedeemedAt = now });
        }
        if (!student) { r.ReviewedAt = now; r.ReviewerId = Actor; }
        if (!r.Move(next, now, Actor, input.Reason?.Trim(), input.AdminNotes)) return Invalid;
        await Notify(r, next.ToString(), now, ct);
        if (student) await Notify(r, "StudentCancelled", now, ct, true);
        if (held) await Available(r, now, ct);
        if (next == Status.Approved && Accepted(r).Total == 0) return await Activate(r, now, ct);
        return null;
    }

    public Task<Result<AdminDetail>> Pay(Guid id, AdmissionPayment input, CancellationToken ct) =>
        Execute<AdminDetail>(input.ClientRequestId, new { pay = id, input }, async now =>
        {
            var r = await Requests.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (r == null) return Missing;
            if (r.Status != Status.Approved) return Invalid;
            if (r.Deadline <= now) return Error.Conflict("Admission.Expired", "");
            var quote = Accepted(r);
            var sum = r.Receipts.Sum(x => x.Amount);
            var valid = paymentValidator.Validate(input);
            if (!valid.IsValid || input.Amount > quote.Total - sum) return Error.Validation("Admission.Payment", "amount");
            if (r.Receipts.Any(x => x.ClientRequestId == input.ClientRequestId)) return Error.Conflict("Admission.Idempotency", "");
            r.Receipts.Add(new() { Id = Guid.Empty, ClientRequestId = input.ClientRequestId, Amount = input.Amount,
                ReceivedBy = Actor, At = now, Notes = input.Notes });
            r.UpdatedAt = now;
            if (sum + input.Amount >= quote.ActivationAmount)
            {
                var error = await Activate(r, now, ct);
                if (error != null) return error;
            }
            await db.SaveChangesAsync(ct);
            return await AdminView(r, ct);
        }, ct);

    public Task<Result<AdminDetail>> ReturnCash(Guid id, CashReturn input, CancellationToken ct) =>
        Execute<AdminDetail>(input.ClientRequestId, new { cashReturn = id, input }, async now =>
        {
            var r = await Requests.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (r == null) return Missing;
            if (!r.Receipts.Any(x => x.ReturnDue)) return Invalid;
            foreach (var receipt in r.Receipts.Where(x => x.ReturnDue))
            {
                receipt.ReturnDue = false;
                receipt.ReturnedAt = now;
                receipt.ReturnedBy = Actor;
            }
            r.UpdatedAt = now;
            await db.SaveChangesAsync(ct);
            return await AdminView(r, ct);
        }, ct);

    private async Task<Error?> Activate(EnrollmentRequest r, DateTimeOffset now, CancellationToken ct)
    {
        var quote = Accepted(r);
        var billing = Guid.NewGuid();
        foreach (var seat in r.Seats.OrderBy(s => s.CohortId))
        {
            var reserved = await seats.ReserveSeatAsync(seat.CohortId, ct);
            if (reserved.IsFailure) return reserved.Error;
            var primary = seat.CohortId == r.CohortId;
            var enrollment = new Enrollment
            {
                Id = primary ? billing : Guid.NewGuid(), StudentId = r.StudentId, CohortId = seat.CohortId,
                BillingEnrollmentId = primary ? null : billing, PlanId = primary ? r.PlanId : null,
                EnrolledAt = now, Status = EnrollmentStatus.Active,
                SnapshotPriceData = new(quote.PlanType ?? PricingPlanType.Full, primary ? quote.Subtotal : 0,
                    primary ? quote.Applied : [], primary ? quote.Total : 0, primary ? quote.Installments : [], "EGP", now)
            };
            seat.EnrollmentId = enrollment.Id;
            db.Add(enrollment);
            if (!primary) continue;
            foreach (var entry in quote.Schedule)
                enrollment.Installments.Add(new Installment { Id = Guid.Empty, EnrollmentId = billing,
                    Amount = entry.Amount, DueDate = entry.DueDate, Sequence = entry.Sequence, CreatedAt = now });
            db.Installments.AddRange(enrollment.Installments);
            foreach (var receipt in r.Receipts.OrderBy(x => x.At).ThenBy(x => x.Id))
            {
                var recorded = PaymentService.Record(db, enrollment, new(receipt.Amount, ReceivedAt: receipt.At,
                    Notes: receipt.Notes), now, receipt.ReceivedBy.ToString(), receipt.ClientRequestId);
                if (recorded.IsFailure) return recorded.Error;
                receipt.PaymentId = recorded.Value.Id;
            }
            foreach (var use in r.Uses)
            {
                use.Status = RedemptionStatus.Redeemed;
                use.EnrollmentId = billing;
                use.RedeemedAt = now;
            }
        }
        if (!r.Move(Status.Enrolled, now, Actor)) return Invalid;
        await Notify(r, "Enrolled", now, ct);
        return null;
    }
}

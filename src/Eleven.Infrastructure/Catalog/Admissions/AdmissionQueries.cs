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

namespace Eleven.Infrastructure.Catalog.Admissions;

public sealed partial class AdmissionService
{
    private static (int Page, int Size) Bounds(int page, int size) => (Math.Clamp(page, 1, 10000000), Math.Clamp(size, 1, 100));
    private static RequestSummary Summary(EnrollmentRequest r) => new(r.Id, $"EA-{r.Number}", r.Status, r.CourseId,
        r.CohortId, r.Kind, r.CreatedAt, r.Deadline, r.NeedsConfirmation, Accepted(r).Total);
    private static PublicEvent Visible(RequestEvent e) => new(e.Previous, e.Status, e.At, e.Reason);

    private IQueryable<EnrollmentRequest> Earlier(EnrollmentRequest request)
    {
        var ids = request.Seats.Select(x => x.CohortId).ToArray();
        return db.EnrollmentRequests.Where(x => x.Status == Status.Waitlisted && x.Seats.Any(s => ids.Contains(s.CohortId))
            && (request.WaitlistedAt == null || x.WaitlistedAt < request.WaitlistedAt ||
                x.WaitlistedAt == request.WaitlistedAt && x.Number < request.Number));
    }

    private IQueryable<Cohort> Catalog => db.Cohorts.AsNoTracking().Include(c => c.Course)!.ThenInclude(x => x!.Translations)
        .Include(c => c.Course)!.ThenInclude(x => x!.Instructors).ThenInclude(x => x.Instructor)!.ThenInclude(i => i!.Translations)
        .AsSplitQuery();

    private string[] Instructors(Course course) => course.Instructors.Where(x => x.Instructor?.IsActive == true)
        .OrderBy(x => x.DisplayOrder).Select(x => x.Instructor!.Translations.OrderByDescending(t => t.LanguageCode == language.Language)
            .Select(t => t.Name).FirstOrDefault() ?? "").ToArray();

    private async Task<RequestDetail> StudentView(EnrollmentRequest r, CancellationToken ct)
    {
        var quote = Accepted(r);
        var ids = Ids(quote.Selection);
        var cohorts = await Catalog.IgnoreQueryFilters().Where(x => ids.Contains(x.Id)).ToListAsync(ct);
        var selected = cohorts.OrderByDescending(c => c.Id == r.CohortId).Select(c => new SeatDto(c.Id, c.CourseId, c.Code,
            c.Course!.Translations.OrderByDescending(t => t.LanguageCode == language.Language).FirstOrDefault()?.Title ?? c.Course.Slug,
            Instructors(c.Course), r.Seats.Single(s => s.CohortId == c.Id).EnrollmentId)).ToArray();
        var received = r.Receipts.Where(x => x.ReturnedAt == null).Sum(x => x.Amount);
        var expired = r.Status == Status.Approved && r.Deadline <= clock.UtcNowOffset;
        var due = r.Status == Status.Approved && !expired ? Math.Max(0, quote.ActivationAmount - received) : 0;
        if (r.Status == Status.Enrolled)
        {
            var billing = r.Seats.Single(s => s.CohortId == r.CohortId).EnrollmentId;
            received = await db.Payments.Where(p => p.EnrollmentId == billing && p.Status == PaymentStatus.Completed).SumAsync(p => p.Amount, ct);
            due = await db.Installments.Where(x => x.EnrollmentId == billing && x.Status != InstallmentStatus.Waived)
                .SumAsync(x => x.Amount - x.PaidAmount, ct);
        }
        return new(Summary(r), quote, selected, r.StudentNotes, r.Reason, r.UpdatedAt, r.ReviewedAt, r.ApprovedAt,
            r.CancelledAt, received, due, r.Receipts.Where(x => x.ReturnDue).Sum(x => x.Amount),
            !expired && r.CanMove(Status.Cancelled), r.CanMove(Status.Approved), r.History.Select(Visible).ToArray(),
            Convert.ToBase64String(r.RowVersion));
    }

    private async Task<AdminDetail> AdminView(EnrollmentRequest r, CancellationToken ct)
    {
        var user = await db.Users.IgnoreQueryFilters().AsNoTracking().SingleAsync(u => u.Id == r.StudentId, ct);
        return new(await StudentView(r, ct), r.StudentId, user.FirstName + " " + user.LastName, user.Email, r.AdminNotes,
            r.ReviewerId, r.Status == Status.Waitlisted ? 1 + await Earlier(r).CountAsync(ct) : null,
            r.History.Select(e => new PrivateEvent(Visible(e), e.Actor, e.Notes)).ToArray(),
            r.Uses.Select(x => new CouponUse(x.DiscountId, x.Code, x.Status, x.Savings, x.ReservedUntil)).ToArray(),
            r.Receipts.Select(x => new ReceiptDto(x.Id, x.Amount, x.At, x.ReceivedBy, x.Notes, x.PaymentId, x.ReturnDue,
                x.ReturnedAt, x.ReturnedBy)).ToArray());
    }

    public async Task<Result<RequestDetail>> Mine(Guid id, CancellationToken ct)
    {
        var r = await Requests.SingleOrDefaultAsync(x => x.Id == id && x.StudentId == Actor, ct);
        return r == null ? Missing : await StudentView(r, ct);
    }

    public async Task<Result<AdminDetail>> Detail(Guid id, CancellationToken ct)
    {
        var r = await Requests.SingleOrDefaultAsync(x => x.Id == id, ct);
        return r == null ? Missing : await AdminView(r, ct);
    }

    public async Task<Result<PagedResult<RequestSummary>>> MyList(Status? status, int page, int pageSize, CancellationToken ct)
    {
        (page, pageSize) = Bounds(page, pageSize);
        var query = db.EnrollmentRequests.AsNoTracking().Where(x => x.StudentId == Actor && (status == null || x.Status == status));
        var count = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(x => x.Number).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new PagedResult<RequestSummary>(rows.Select(Summary).ToArray(), count, page, pageSize);
    }

    private IQueryable<EnrollmentRequest> Period(DateTimeOffset? from, DateTimeOffset? to) =>
        db.EnrollmentRequests.AsNoTracking().Where(x => (from == null || x.CreatedAt >= from) && (to == null || x.CreatedAt < to));

    public async Task<Result<PagedResult<AdminRow>>> List(AdmissionsFilter f, CancellationToken ct)
    {
        var (page, size) = Bounds(f.Page, f.PageSize);
        var q = Period(f.From, f.To);
        if (f.Status != null) q = q.Where(x => x.Status == f.Status);
        if (f.CourseId != null) q = q.Where(x => x.Seats.Any(s => db.Cohorts.Any(c => c.Id == s.CohortId && c.CourseId == f.CourseId)));
        if (f.CohortId != null) q = q.Where(x => x.Seats.Any(s => s.CohortId == f.CohortId));
        if (f.RequestNumber != null)
        {
            long.TryParse(f.RequestNumber.Replace("EA-", "", StringComparison.OrdinalIgnoreCase), out var number);
            q = q.Where(x => x.Number == number);
        }
        if (!string.IsNullOrWhiteSpace(f.PromoCode))
        {
            var token = "\"Code\":" + JsonSerializer.Serialize(f.PromoCode.Trim().ToUpperInvariant());
            q = q.Where(x => x.QuoteJson.Contains(token));
        }
        var query = from r in q join u in db.Users.IgnoreQueryFilters() on r.StudentId equals u.Id
            select new { Request = r, Name = u.FirstName + " " + u.LastName, u.Email,
                Position = r.Status == Status.Waitlisted ? 1 + db.EnrollmentRequests.Count(x => x.Status == Status.Waitlisted &&
                    (x.WaitlistedAt < r.WaitlistedAt || x.WaitlistedAt == r.WaitlistedAt && x.Number < r.Number) &&
                    x.Seats.Any(s => r.Seats.Any(t => t.CohortId == s.CohortId))) : (int?)null };
        if (f.StudentName != null) query = query.Where(x => x.Name.Contains(f.StudentName));
        if (f.Email != null) query = query.Where(x => x.Email!.Contains(f.Email));
        var count = await query.CountAsync(ct);
        query = f.Sort switch
        {
            "fifo" => query.OrderBy(x => x.Request.WaitlistedAt).ThenBy(x => x.Request.Number),
            "oldest" => query.OrderBy(x => x.Request.Number),
            "name" => query.OrderBy(x => x.Name).ThenBy(x => x.Request.Number),
            _ => query.OrderByDescending(x => x.Request.Number)
        };
        var rows = await query.Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return new PagedResult<AdminRow>(rows.Select(x => new AdminRow(Summary(x.Request), x.Request.StudentId,
            x.Name, x.Email, x.Position)).ToArray(), count, page, size);
    }

    public async Task<Result<AdmissionsStats>> Statistics(DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct)
    {
        var groups = await Period(from, to).GroupBy(x => x.Status).Select(x => new { x.Key, Count = x.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        int Count(Status status) => groups.GetValueOrDefault(status);
        var total = groups.Values.Sum();
        return new AdmissionsStats(total, Count(Status.Pending), Count(Status.Approved), Count(Status.Rejected),
            Count(Status.Waitlisted), Count(Status.Cancelled), Count(Status.Expired), Count(Status.Enrolled),
            total == 0 ? 0 : MoneyMath.Round2(100m * Count(Status.Enrolled) / total));
    }

    public Task<Result<TrialSetting>> SetTrial(Guid cohortId, TrialSetting input, CancellationToken ct) =>
        db.WriteAsync<TrialSetting>(async () =>
        {
            var c = await db.Cohorts.SingleOrDefaultAsync(x => x.Id == cohortId, ct);
            if (c == null) return Error.NotFound("Cohort.NotFound", "");
            if (c.IsTrial != input.IsTrial && (c.EnrolledCount > 0 || await db.RequestSeats.AnyAsync(x => x.CohortId == cohortId && x.Open, ct)))
                return Error.Conflict("Admission.Occupied", "");
            c.IsTrial = input.IsTrial;
            return input;
        }, ct);

    public async Task<Result<PagedResult<AvailableCohort>>> Cohorts(Guid courseId, int page, int pageSize, CancellationToken ct)
    {
        (page, pageSize) = Bounds(page, pageSize);
        var now = clock.UtcNowOffset;
        var today = AcademyDate.Today(now, academy.Value.GetTimeZoneInfo());
        var q = Catalog.Where(c => c.CourseId == courseId && c.Status == CohortStatus.Open && c.Course!.IsPublished && c.EndDate >= today);
        var count = await q.CountAsync(ct);
        var rows = await q.Include(x => x.Sessions).OrderBy(x => x.StartDate).ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var ids = rows.Select(x => x.Id).ToArray();
        var holds = await db.RequestSeats.Where(x => ids.Contains(x.CohortId) && x.Request.Status == Status.Approved &&
            x.Request.Deadline > now).GroupBy(x => x.CohortId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        return new PagedResult<AvailableCohort>(rows.Select(c =>
        {
            int? available = c.Capacity == null ? null : Math.Max(0, c.Capacity.Value - c.EnrolledCount - holds.GetValueOrDefault(c.Id));
            return new AvailableCohort(c.Id, courseId, c.Code, c.StartDate, c.EndDate, c.Location, Instructors(c.Course!),
                c.Sessions.OrderBy(x => x.StartsAt).Select(x => new Meeting(x.Id, x.Title, x.StartsAt, x.EndsAt, x.Room)).ToArray(),
                c.Capacity, available, available == 0, available == 0, c.IsTrial);
        }).ToArray(), count, page, pageSize);
    }

    public async Task<Result<PagedResult<PublicPlan>>> Plans(Guid courseId, int page, int pageSize, CancellationToken ct)
    {
        (page, pageSize) = Bounds(page, pageSize);
        var now = clock.UtcNowOffset;
        var q = db.PricingPlans.AsNoTracking().Where(x => x.CourseId == courseId && x.Course.IsPublished && x.IsActive &&
            (x.StartsAt == null || x.StartsAt <= now) && (x.EndsAt == null || x.EndsAt > now));
        var count = await q.CountAsync(ct);
        var rows = await q.OrderBy(x => x.Price).ThenBy(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new PagedResult<PublicPlan>(rows.Select(x => new PublicPlan(x.Id, x.CourseId, x.Name, x.Type, x.Price, x.DiscountedPrice,
            x.InstallmentsCount, InstallmentSplitter.Split(x.DiscountedPrice ?? x.Price, x.InstallmentsCount), "EGP")).ToArray(),
            count, page, pageSize);
    }

    public async Task<Result<PagedResult<PublicPackage>>> Packages(int page, int pageSize, CancellationToken ct)
    {
        (page, pageSize) = Bounds(page, pageSize);
        var q = db.Packages.AsNoTracking().Where(x => x.IsActive && x.Courses.Any() &&
            !x.Courses.Any(pc => !db.Courses.Any(c => c.Id == pc.CourseId && c.IsPublished)));
        var count = await q.CountAsync(ct);
        var rows = await q.Include(x => x.Translations).Include(x => x.Courses).AsSplitQuery().OrderBy(x => x.DisplayOrder)
            .ThenBy(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new PagedResult<PublicPackage>(rows.Select(p =>
        {
            var t = p.Translations.OrderByDescending(t => t.LanguageCode == language.Language).FirstOrDefault();
            return new PublicPackage(p.Id, t?.Name ?? p.Slug, t?.Description ?? "", p.Price, "EGP",
                p.Courses.OrderBy(x => x.DisplayOrder).Select(x => x.CourseId).ToArray());
        }).ToArray(), count, page, pageSize);
    }
}

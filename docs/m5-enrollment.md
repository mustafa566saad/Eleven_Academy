# M5 Enrollment & Cash Payments — Reference

> This document is the canonical reference for M5. M6, M9, and M10 must read it before touching any enrollment or payment logic.

---

## 1. Business Rules & Defaults

| Rule | Detail |
|------|--------|
| One enrollment per student+cohort | A student may not have two Active or Suspended enrollments for the same cohort (DB unique-filtered index). |
| Pricing plans | Full = 1 installment; Monthly = N installments (day-of-month clamped to last day of month). |
| Cash payments only | M5 supports `CashPaymentGateway` only. `Method = Cash`, `Status = Completed` immediately. |
| Partial payments allowed | A payment may be less than any single installment; FIFO allocator fills earliest-due installments first. |
| Target installment | `RecordPaymentRequest.TargetInstallmentId` overrides FIFO allocation to a named installment. |
| Refund once | A payment in `Completed` status may be refunded once; a second refund returns 409. |
| Refund reversal | Reverses all `PaymentAllocation` rows for the payment; a `Waived` installment stays Waived after reversal. |
| Status transitions | Active ↔ Suspended; Active → Completed; Active / Suspended → Cancelled. See `EnrollmentTransitions.cs`. |
| Cancellation | Releases the cohort seat and waives all Pending/Overdue installments (PaidAmount kept). |
| Overdue (persisted) | Background job runs at startup and every `Overdue:IntervalHours` hours; sets Pending → Overdue where `DueDate < today` and `PaidAmount < Amount` and enrollment is Active or Suspended. |
| Overdue (read-time) | `InstallmentRules.EffectiveStatus` recalculates overdue at read time using `IDateTimeProvider`. |
| Grace period | `GraceDays` SiteSetting (default 3, seeded idempotently). Access is Allowed when `(today − DueDate).Days ≤ GraceDays` for the worst overdue installment. |
| Payment-blocking switch | `EnforcePaymentBlock` SiteSetting (default `false`, seeded idempotently). When `false`, students whose installments exceed grace days are not blocked (decision relaxed to `Allowed`). When `true`, `Access.PaymentOverdue` (403) is enforced. |

---

## 2. Endpoints

### Admin (require `enrollments.*` or `payments.*` permission)

| Method | Path | Permission | Notes |
|--------|------|-----------|-------|
| `POST` | `/api/v1/admin/enrollments` | `enrollments.write` | 201 + `Location` header; validates student, cohort, plan, no duplicate. |
| `GET` | `/api/v1/admin/enrollments` | `enrollments.read` | Paginated; filters: `studentId`, `cohortId`, `status`. |
| `GET` | `/api/v1/admin/enrollments/overdue` | `enrollments.read` | Paginated overdue enrollments; filters: `cohortId`, `studentId`, `exceedsGrace`, `minDaysOverdue`; ordered by `oldestOverdueDays` desc. |
| `GET` | `/api/v1/admin/enrollments/{id}` | `enrollments.read` | Full detail DTO. |
| `GET` | `/api/v1/admin/enrollments/{id}/installments` | `enrollments.read` | Items (sequence, dueDate, amount, paidAmount, remaining, effectiveStatus) + balance summary. |
| `PATCH` | `/api/v1/admin/enrollments/{id}/status` | `enrollments.write` | Body: `{Action, Reason?}` where Action ∈ {Suspend, Reactivate, Complete, Cancel}. |
| `POST` | `/api/v1/admin/enrollments/{id}/payments` | `payments.write` | Records a cash payment; returns payment + updated balance. |
| `POST` | `/api/v1/admin/payments/{id}/refund` | `payments.refund` | Refunds a Completed payment; body: `{Reason}` (required, ≤ 500 chars). |

### Student (`[Authorize]`, any authenticated user; all queries filtered to `ICurrentUserService.UserId`)

| Method | Path | Notes |
|--------|------|-------|
| `GET` | `/api/v1/me/enrollments` | List all own enrollments. |
| `GET` | `/api/v1/me/enrollments/{id}/installments` | Own installments + balance; effectiveStatus included; no admin-only fields. |
| `GET` | `/api/v1/me/payments` | Paginated, newest first; refunded payments shown with status. |
| `GET` | `/api/v1/me/cohorts/{cohortId}/sessions` | 200 with session list (type, times, MeetingLink, Room) **or** 403 — see §3. |

> [!IMPORTANT]
> Student DTOs **must not** include `ReceivedBy`, internal notes, `GatewayName`, `GatewayTransactionId`, or `GatewayStatus`. Add a serialization test to guard this in every milestone that touches these DTOs.

---

## 3. `IEnrollmentAccessService` — How M6 Must Use It

**Interface** (Application layer):
```csharp
Task<AccessDecision> CheckAsync(Guid studentId, Guid cohortId, CancellationToken ct);
```

**`AccessDecision` values and HTTP responses:**

| Decision | HTTP | ProblemDetails code |
|----------|------|---------------------|
| `Allowed` | 200 — serve content | — |
| `DeniedOverdue` | 403 | `Access.PaymentOverdue` |
| `DeniedStatus` | 403 | `Access.NotActive` |
| `NotEnrolled` | 403 | `Access.NotEnrolled` |

**Algorithm (implemented in `EnrollmentAccessService`):**
1. Load enrollment with installments for `(studentId, cohortId)`.
2. If none → `NotEnrolled`.
3. If status ∉ {Active, Completed} → `DeniedStatus`.
4. Find the worst installment: earliest due date where `EffectiveStatus == Overdue`.
5. If `(AcademyDate.Today − DueDate).Days > GraceDays` → `DeniedOverdue`.
6. If `DeniedOverdue`, consult `IEnforcePaymentBlockProvider`. If `EnforcePaymentBlock` is `false` (default), log an Info message and relax decision to `Allowed`. If `true`, return `DeniedOverdue`.
7. Otherwise → `Allowed`.

**GraceDays & Payment Block Provider:**
- `GraceDays` are read from `SiteSetting` key `GraceDays` by `IGraceDaysProvider` (fallback to 3), cached with `IMemoryCache` for `Access:GraceDaysCacheSeconds` (default 60 s).
- `EnforcePaymentBlock` is read from `SiteSetting` key `EnforcePaymentBlock` by `IEnforcePaymentBlockProvider` (`true` only for case-insensitive `"true"`, anything else or missing is `false`), cached using the same `Access:GraceDaysCacheSeconds` TTL.

### Payment-Blocking Switch & Overdue Enrollments List (M5-P1)
- **Domain logic (`PaymentStateRules`)**: Pure helper `PaymentState Describe(IReadOnlyList<InstallmentState> installments, DateOnly today, int graceDays)` returning overdue metrics (`IsOverdue`, `OverdueAmount`, `OverdueCount`, `OldestOverdueDays`, `ExceedsGrace`). An installment is overdue only if unpaid, non-waived, and `DueDate < today` (due today is NOT overdue).
- **Admin Overdue List (`GET /api/v1/admin/enrollments/overdue`)**: Backed by `IOverdueEnrollmentQueryService` (`OverdueEnrollmentQueryService`). Performs a single projected query over `Enrollments` joined with `Users` and aggregating `Installments` via `EF.Functions.DateDiffDay`. Excludes `Cancelled` and `Completed` enrollments. Filters: `cohortId`, `studentId`, `exceedsGrace` (boolean), `minDaysOverdue` (int). Ordered by `oldestOverdueDays` descending. Free of N+1 database roundtrips.

> [!IMPORTANT]
> **Do NOT re-implement access logic in M6.** Register `IEnrollmentAccessService` and call it directly for materials, assignments, recordings, and any cohort-scoped resource.

---

## 4. Indexes M10 Reports Rely On

The following indexes were created in M5 EF configurations. M10 must not add redundant indexes and must write queries that use these.

| Index | Table | Columns | Purpose |
|-------|-------|---------|---------|
| Revenue by date | `Payments` | `(EnrollmentId)` | Revenue per enrollment |
| Revenue by period | `Payments` | `(ReceivedAt)` | Revenue grouped by date range |
| Overdue report | `Installments` | `(Status, DueDate)` | Count/days-overdue aggregation |
| Per-enrollment schedule | `Installments` | `(EnrollmentId, DueDate)` | Per-enrollment schedule queries |
| Active enrollment lookup | `Enrollments` | `(StudentId, CohortId)` unique filtered (non-cancelled) | Duplicate-enrollment guard + access check |
| Discount usage | `DiscountRedemptions` | `(DiscountId)` | Discount usage counts for reports |

---

## 5. Queries M9 Notifications Should Reuse

### "Due soon" notification
```csharp
// Mirror the OverdueDetectionService pattern — do NOT introduce a second full-table scan
dbContext.Installments
    .Where(i => i.Status == InstallmentStatus.Pending
             && i.DueDate == today.AddDays(notifyDaysBefore)
             && (i.Enrollment.Status == EnrollmentStatus.Active
              || i.Enrollment.Status == EnrollmentStatus.Suspended))
    .Select(i => new { i.EnrollmentId, i.Id, i.DueDate, i.Amount, i.Enrollment.StudentId })
```

### "Overdue" notification trigger
- **Do not run a second scan.** Hook into `OverdueDetectionHostedService`: after `MarkOverdueAsync` returns a non-zero count, query the rows just flipped (`Status == Overdue && UpdatedAt >= runStart`) for notification dispatch.
- Alternatively, subscribe to a domain event raised by the hosted service (M9 may introduce domain events; keep `OverdueDetectionService` clean until then).
- Use `InstallmentRules.EffectiveStatus` for read-time display; use the **persisted** `Overdue` status to trigger notifications to avoid duplicates across restarts.

---

## 6. Configuration Settings

| Key | Default | Startup fails if invalid? | Description |
|-----|---------|--------------------------|-------------|
| `Academy:TimeZone` | `Africa/Cairo` | ✅ Yes | IANA timezone for `AcademyDate.Today`; validated via `TimeZoneInfo.FindSystemTimeZoneById` / IANA converter on startup. |
| `Overdue:Enabled` | `true` | No | Set `false` in tests to disable `OverdueDetectionHostedService`. |
| `Overdue:IntervalHours` | `24` | No | `PeriodicTimer` interval for the hosted service. |
| `Access:GraceDaysCacheSeconds` | `60` | No | `IMemoryCache` TTL for the `GraceDays` SiteSetting. Set `0` to disable cache (integration tests use `0`). |

**Test overrides** (applied in `CustomWebApplicationFactory`):
```json
{
  "Overdue:Enabled": "false",
  "Academy:TimeZone": "Africa/Cairo",
  "Access:GraceDaysCacheSeconds": "0"
}
```

---

## 7. Seeded Data

| Setting | Key | Value | Idempotent? |
|---------|-----|-------|------------|
| Grace days | `GraceDays` | `3` | ✅ Inserted only if the row does not exist |
| Payment block switch | `EnforcePaymentBlock` | `false` | ✅ Inserted only if the row does not exist |

---

## 8. Key Domain Types

| Type | Namespace | Notes |
|------|-----------|-------|
| `Enrollment` | `Eleven.Domain.Entities` | Soft-deletable, row-versioned. |
| `Installment` | `Eleven.Domain.Entities` | Row-versioned; `EffectiveStatus` computed by `InstallmentRules`. |
| `Payment` | `Eleven.Domain.Entities` | Soft-deletable. |
| `PaymentAllocation` | `Eleven.Domain.Entities` | Join between Payment and Installment. |
| `DiscountRedemption` | `Eleven.Domain.Entities` | Join between Discount and Student per enrollment. |
| `PaymentStateRules` | `Eleven.Domain.Enrollments` | Pure overdue analysis returning `PaymentState` (`IsOverdue`, `OverdueAmount`, `OverdueCount`, `OldestOverdueDays`, `ExceedsGrace`). |
| `EnrollmentStatus` | `Eleven.Domain.Enrollments` | Active, Suspended, Completed, Cancelled. |
| `InstallmentStatus` | `Eleven.Domain.Enrollments` | Pending, Paid, Overdue, Waived. |
| `EnrollmentAction` | `Eleven.Domain.Enrollments` | Suspend, Reactivate, Complete, Cancel. |
| `EnrollmentTransitions` | `Eleven.Domain.Enrollments` | Pure transition matrix; no EF dependencies. |
| `InstallmentRules` | `Eleven.Domain.Enrollments` | `EffectiveStatus(installment, today)` — read-time overdue logic. |
| `EnrollmentAccessPolicy` | `Eleven.Domain.Enrollments` | Pure: takes enrollment + installments + graceDays + today → `AccessDecision`. |
| `BalanceCalculator` | `Eleven.Domain.Enrollments` | Computes `EnrollmentBalance` from installments. |
| `AcademyDate` | `Eleven.Domain.Common` | Converts UTC now to `DateOnly` using `Academy:TimeZone`. |
| `AcademyOptions` | `Eleven.Infrastructure` | Bound from `Academy:*`; validated at startup. |

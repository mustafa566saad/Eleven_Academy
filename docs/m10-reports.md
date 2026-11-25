# M10 – Admin Dashboard & Reports

This document describes the Admin Dashboard and Reporting endpoints delivered in Milestone 10 (`M10-T0` through `M10-T8`).

---

## 1. Metric Definitions & Formulas

All monetary figures are returned in **EGP** as `decimal` rounded via `MoneyMath.Round2` (`MidpointRounding.AwayFromZero`). All "today" and date-range boundary calculations use `AcademyDate.Today(dateTimeProvider.UtcNowOffset, academyOptions.Value.GetTimeZoneInfo())` (configured via `Academy:TimeZone`, default `Africa/Cairo`).

1. **Admin Dashboard (`GET /api/v1/admin/dashboard`)**:
   - `activeStudentCount`: Distinct `StudentId` across non-deleted `Enrollments` with `Status == Active` where the linked `ApplicationUser` has `IsActive == true && !IsDeleted`.
   - `activeEnrollmentCount`: Count of non-deleted `Enrollments` with `Status == Active`.
   - `totalRevenueCollected`: `MoneyMath.Round2(Sum(Payment.Amount))` for `Payment.Status == Completed` belonging to non-deleted enrollments (excludes `PaymentStatus.Refunded`; defaults to `0.00`).
   - `outstandingBalance`: `MoneyMath.Round2(Sum(Installment.Amount - Installment.PaidAmount))` across unpaid non-waived installments (`PaidAmount < Amount && Status != Waived`) belonging to `Active` or `Suspended` non-deleted enrollments.
   - `overdueInstallmentCount`: Count of unpaid non-waived installments (`PaidAmount < Amount && Status != Waived && DueDate < today`) belonging to `Active` or `Suspended` non-deleted enrollments (read-time accurate).
   - `cohortFillRates`: For every non-deleted cohort with `Status in {Open, InProgress}`, returns `{ cohortId, cohortCode, courseTitle, enrolledCount, capacity, fillRatePercentage }` ordered by `fillRatePercentage desc` (nulls last), then `cohortCode asc`:
     $$\text{fillRatePercentage} = \begin{cases} \text{null} & \text{if } \text{capacity} \text{ is null or } \le 0 \\ \text{Round2}\!\left(\frac{\text{enrolledCount}}{\text{capacity}} \times 100\right) & \text{otherwise} \end{cases}$$
     `courseTitle` uses `ILanguageContext.Language` with `"ar"` fallback.
2. **Revenue Report (`GET /api/v1/admin/reports/revenue`)**:
   - Optional `from` and `to` (`DateOnly`, inclusive in `Academy:TimeZone`). Defaults: `to = today`, `from = to.AddMonths(-6)`. Rejects `from > to` with `400 ValidationProblemDetails`.
   - `groupBy`: `month` (default, key `yyyy-MM`, start = 1st of month, end = last day of month) or `week` (ISO Monday-start week, key `yyyy-MM-dd` = Monday, end = Sunday). Unknown values return `400`.
   - Includes only `PaymentStatus.Completed` payments on non-deleted enrollments with `ReceivedAt` in `[fromUtc, toUtcExclusive)`. Bucketed via `RevenueBucketBuilder.Build` in chronological order.
3. **Enrollments Report (`GET /api/v1/admin/reports/enrollments`)**:
   - Optional `from`/`to` (`DateOnly`, inclusive against `EnrolledAt` converted to UTC bounds in `Academy:TimeZone`), `courseId`, and `cohortId`. Rejects `from > to` with `400`.
   - Aggregates non-deleted enrollments by `(CourseId, CohortId, Status)` via `EnrollmentReportAggregator.BuildCounts`, returning overall `statusBreakdown` (`active`, `suspended`, `completed`, `cancelled`, `total`) and per-cohort `items` ordered by `totalCount desc`, then `cohortCode asc`.
4. **Attendance Report (`GET /api/v1/admin/reports/attendance`)**:
   - Optional `cohortId`, `from`, `to` (`DateOnly` on `Session.StartsAt`). Rejects `from > to` with `400`.
   - Reuses M7's exact SQL grouped-counts pattern over non-deleted trackable sessions (`Live`, `InPerson`) excluding `Cancelled` enrollments, plus `AttendanceCounts.Combine` and `AttendanceCalculator.Summarize`:
     $$\text{attendancePercentage} = \text{Round2}\!\left(\frac{\text{Present} + \text{Late}}{\text{Present} + \text{Late} + \text{Absent}} \times 100\right)$$
     (`Excused` is excluded from numerator and denominator; denominator `0` yields `null`).
5. **Overdue Installments Report (`GET /api/v1/admin/reports/overdue`)**:
   - Paginated (`page >= 1`, `pageSize` clamped to `1..100`) list of individual overdue installments (`PaidAmount < Amount && Status != Waived && DueDate < today`) on `Active` or `Suspended` non-deleted enrollments.
   - Excludes due-today (`DueDate == today`), future, fully paid, waived, and `Cancelled`/`Completed` enrollment installments.
   - Optional filters: `cohortId`, `studentId`, `minDaysOverdue` (`>= 0`, evaluated via `EF.Functions.DateDiffDay(DueDate, today)`).
   - Ordered by `daysOverdue desc` (`DueDate asc`), then `InstallmentId asc`. Returns `totalOverdueAmount` across the full filtered set alongside `totalCount` and paged `items`.

---

## 2. Endpoints

All M10 endpoints require `[Authorize]` and `[HasPermission(Permissions.ReportsView)]` (`reports.view`, seeded for `SuperAdmin` and `Admin`).

| Method | Route | Query Parameters | Purpose |
|---|---|---|---|
| `GET` | `/api/v1/admin/dashboard` | `?lang=` (optional) | Academy KPIs + active cohort fill rates |
| `GET` | `/api/v1/admin/reports/revenue` | `from`, `to`, `groupBy=month\|week` | Chronological revenue totals by month or ISO week |
| `GET` | `/api/v1/admin/reports/enrollments` | `from`, `to`, `courseId`, `cohortId`, `?lang=` | Overall & per-cohort enrollment status breakdown |
| `GET` | `/api/v1/admin/reports/attendance` | `cohortId`, `from`, `to`, `?lang=` | Overall & per-cohort attendance rates (M7 reuse) |
| `GET` | `/api/v1/admin/reports/overdue` | `cohortId`, `studentId`, `minDaysOverdue`, `page`, `pageSize` | Paginated overdue installments with contact details & total overdue amount |

---

## 3. Index Inventory & Query-Count Guarantees

All M10 services use `AsNoTracking()` with server-side SQL aggregation/projection and zero row-level entity loading for aggregates. `ReportsEndToEndTests.AllFiveReports_ConstantSqlQueryCount_NoNPlusOne` verifies that every endpoint executes a **constant O(1)** number of SQL queries as cohorts, students, enrollments, payments, installments, and attendance records scale:

- **Reused M5 / M7 indexes**:
  - `Payments`: `(EnrollmentId)`, `(ReceivedAt)`, unique filtered `(EnrollmentId, ClientRequestId)`
  - `Installments`: `(EnrollmentId)`, `(EnrollmentId, DueDate)`, `(Status, DueDate)`
  - `Enrollments`: `(StudentId)`, `(CohortId)`, `(PlanId)`, `(IsDeleted)`, unique filtered `(StudentId, CohortId)`
  - `Cohorts`: `(CourseId)`, `(CourseId, Status)`, `(IsDeleted)`
  - `AttendanceRecords`: unique filtered `(SessionId, StudentId)`, `(SessionId)`, `(StudentId)`, `(IsDeleted)`
- **Added in M10 (`AddReportingIndexes` migration)**:
  - `Enrollments`: `(Status)`, `(EnrolledAt)`
  - `Payments`: `(Status, ReceivedAt)`
  - `Cohorts`: `(Status)`

---

## 4. Deviations from `docs/05-roadmap.md` & `docs/04-api-design.md`

- **Reporting indexes added early in M10**: `docs/05-roadmap.md` noted indexes could land in M11; M10 added the 4 missing composite/filter indexes (`AddReportingIndexes`) directly in M10-T2 so reporting queries are indexed from day one.
- **Overdue report response shape**: Returns `totalOverdueAmount` alongside pagination metadata (`totalCount`, `page`, `pageSize`, `items`) so the admin UI can render both the filtered overdue total and paginated rows in a single call.
- **Attendance report optional date range**: Added optional `from` and `to` (`DateOnly`) query parameters alongside `cohortId` to match the roadmap's "for the given period" requirement consistently across all M10 reports.

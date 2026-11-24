# M10 Rules (read once per task)
Also read `docs/m9/RULES.md` (and the older rules files it chains to: `docs/m8/RULES.md`, `docs/m7/RULES.md`, `docs/m6/RULES.md`, `docs/m5/RULES.md`, `docs/m4/RULES.md`, `docs/m3/RULES.md`).

## ONE-WAY WORKFLOW
1. Read `docs/m10/RULES.md`, `docs/m10/CONTEXT.md`, and ONLY the files in the task's READ ONLY list. No directory listings, no repo-wide grep, no exploring.
2. Plan in at most 10 lines. Do not re-plan later.
3. Write each new file ONCE in as few tool calls as possible. Never re-open or re-verify a file you just wrote.
4. Edit existing files ONLY if the task lists them under EDIT. Everything else is add-only. Never edit files created by earlier tasks.
5. Build ONCE: `dotnet build -nologo -v q` (must succeed with 0 warnings). On errors, open only the files named in the errors, fix, rebuild.
6. Migrations only in T2: at most one `dotnet ef migrations add` only if indexes are added; never hand-edit generated files.
7. Tests: run only the new test classes per task (`dotnet test --filter "FullyQualifiedName~<Class>" --no-build --nologo`), fix only failures. Run the full `dotnet test` suite ONCE in T8.
8. Finish: append max 6 lines to `## Done Log` in `docs/m10/CONTEXT.md` (task, new paths worth reusing, new interfaces/helpers, deviations). Commit `feat(m10-tK): <title>`. Reply in max 10 lines.
9. STOP if blocked by an earlier task's code; report the block and do not alter earlier code outside EDIT.

## M10 CONVENTIONS
- Namespace for auto-registration: `Eleven.Infrastructure.Catalog.Reports` (auto-scanned by `AddCatalogServices()`).
- Pure domain rules live in `Eleven.Domain/Reports/` (no EF, DI, IO, clock, DB). Time always comes from `IDateTimeProvider` and `AcademyDate.Today(dateTimeProvider.UtcNowOffset, academyOptions.Value.GetTimeZoneInfo())`.
- Permissions: reuse existing `Permissions.ReportsView` (`"reports.view"`, already in `Permissions.cs` and `DbSeeder.cs`).

## M10 AUTHORITATIVE BUSINESS RULES
a) **Permission & routing**: ALL M10 endpoints live under `/api/v1/admin/...`, require `[Authorize]` at class level, and `[HasPermission(Permissions.ReportsView)]` (`reports.view`).
b) **Query discipline & rounding**: All reads MUST use `AsNoTracking()` + server-side SQL aggregation/projection (zero row-level entity loading for aggregates; constant query count; no N+1). All monetary values use `decimal` rounded with `MoneyMath.Round2` (EGP). All "today" calculations use `AcademyDate.Today(dateTimeProvider.UtcNowOffset, academyOptions.Value.GetTimeZoneInfo())`.
c) **Dashboard (`GET /api/v1/admin/dashboard`)**:
   - `activeStudentCount`: distinct non-deleted active users (`IsActive == true && !IsDeleted`) with >= 1 `EnrollmentStatus.Active` non-deleted enrollment.
   - `activeEnrollmentCount`: count of non-deleted enrollments with `Status == EnrollmentStatus.Active`.
   - `totalRevenueCollected`: sum of `Payment.Amount` for payments belonging to non-deleted enrollments with `Status == PaymentStatus.Completed` (excludes `PaymentStatus.Refunded`).
   - `outstandingBalance`: sum of `(Installment.Amount - Installment.PaidAmount)` across unpaid non-waived installments (`PaidAmount < Amount && Status != InstallmentStatus.Waived`) belonging to `Active` or `Suspended` non-deleted enrollments.
   - `overdueInstallmentCount`: count of unpaid non-waived installments (`PaidAmount < Amount && Status != InstallmentStatus.Waived && DueDate < today`) belonging to `Active` or `Suspended` non-deleted enrollments (read-time accurate via `today = AcademyDate.Today`).
   - `cohortFillRates`: for every non-deleted cohort with `Status in {CohortStatus.Open, CohortStatus.InProgress}`, return `{ cohortId, cohortCode, courseTitle (lang-aware with ar fallback), enrolledCount, capacity, fillRatePercentage }` where `fillRatePercentage = MoneyMath.Round2((decimal)enrolledCount / capacity * 100m)` or `null` if `capacity` is `null` or `<= 0`.
d) **Revenue Report (`GET /api/v1/admin/reports/revenue?from=&to=&groupBy=month|week`)**:
   - `from` and `to` are optional `DateOnly` (inclusive in academy date; default: last 6 months up to `today` if both omitted; reject `from > to` with 400/422).
   - `groupBy`: `month` (default, key `yyyy-MM`) or `week` (ISO week Monday-start date `yyyy-MM-dd`); reject unknown values with 400/422.
   - Includes only `PaymentStatus.Completed` payments (non-refunded) on non-deleted enrollments. Returns `totalRevenue`, `paymentCount`, `currency: "EGP"`, `from`, `to`, `groupBy`, and `periods: [{ periodKey, periodStart, periodEnd, revenue, paymentCount }]` ordered chronologically.
e) **Enrollments Report (`GET /api/v1/admin/reports/enrollments?from=&to=&courseId=&cohortId=`)**:
   - Optional `from`/`to` (`DateOnly`, inclusive against `EnrolledAt` converted to academy date UTC day bounds—keep consistent across M10), optional `courseId`, optional `cohortId`.
   - Returns `totalEnrollments`, status breakdown (`active`, `suspended`, `completed`, `cancelled`), and grouped `items` per `(courseId, cohortId)` with `courseTitle` (lang-aware), `cohortCode`, counts by status, and `totalCount`.
f) **Attendance Report (`GET /api/v1/admin/reports/attendance?cohortId=&from=&to=`)**:
   - Reuses M7's exact SQL grouped-counts query over trackable non-deleted sessions (`Live`, `InPerson`) excluding `Cancelled` enrollments, plus `AttendanceCalculator.Summarize` and `AttendanceCounts.Combine`.
   - Returns `overall` (`present`, `late`, `absent`, `excused`, `attendancePercentage`) and `cohorts: [{ cohortId, cohortCode, courseTitle, present, late, absent, excused, attendancePercentage }]`.
g) **Overdue Report (`GET /api/v1/admin/reports/overdue?cohortId=&studentId=&minDaysOverdue=&page=1&pageSize=20`)**:
   - Paginated list (max `pageSize = 100`) of individual overdue installments (`PaidAmount < Amount && Status != InstallmentStatus.Waived && DueDate < today`) on `Active` or `Suspended` non-deleted enrollments.
   - Returns per item: `installmentId`, `enrollmentId`, `sequenceNumber`, `studentId`, `studentName`, `studentEmail`, `studentPhone`, `cohortId`, `cohortCode`, `dueDate`, `amount`, `paidAmount`, `remainingAmount`, `daysOverdue`.
   - Ordered by `daysOverdue desc`, then `dueDate asc`. Also returns `totalOverdueAmount` across the filtered set.

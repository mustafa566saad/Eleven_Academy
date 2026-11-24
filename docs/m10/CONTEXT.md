# M10 Context

## Facts (verified from repo)
| # | Question | Fact (path + signature) |
|---|---|---|
| F1 | `reports.view` in `Permissions.cs` & `DbSeeder.cs` | YES — `Permissions.ReportsView = "reports.view"` is in `src/Eleven.Domain/Constants/Permissions.cs` (`Permissions.All`) and seeded in `src/Eleven.Infrastructure/Persistence/DbSeeder.cs` for `SuperAdmin` and `Admin`. |
| F2 | `Payment` fields/enum & existing EF indexes | `Payment` (`src/Eleven.Domain/Entities/Payment.cs`): `Id`, `EnrollmentId`, `Amount` (`decimal`), `Method` (`PaymentMethod`), `Status` (`PaymentStatus { Completed, Refunded }`), `ReceivedAt` (`DateTimeOffset`), `RefundedAt` (`DateTimeOffset?`); no `IsSoftDeletable` on `Payment` (filtered via `Enrollment.IsDeleted`). Indexes: `Payments` (`EnrollmentId`), (`ReceivedAt`), unique filtered (`EnrollmentId, ClientRequestId`); `Installments` (`EnrollmentId`), (`EnrollmentId, DueDate`), (`Status, DueDate`); `Enrollments` (`StudentId`), (`CohortId`), (`PlanId`), (`IsDeleted`), unique filtered (`StudentId, CohortId`). |
| F3 | `Cohort` fields & `CohortStatus` enum | `Cohort` (`src/Eleven.Domain/Entities/Cohort.cs`): `Id`, `CourseId`, `Code`, `Capacity` (`int?`), `EnrolledCount` (`int`), `Status` (`CohortStatus`), `IsDeleted` (`ISoftDeletable`). `CohortStatus` (`src/Eleven.Domain/Enums/CohortStatus.cs`): `Draft = 0`, `Open = 1`, `InProgress = 2`, `Completed = 3`, `Cancelled = 4`. |
| F4 | M7 `AttendanceCalculator`, `AttendanceCounts`, `AttendanceSummaryQueryService` | `AttendanceCalculator.Summarize(AttendanceCounts counts)` (`src/Eleven.Domain/Attendance/AttendanceCalculator.cs`); `AttendanceCounts(int Present, int Absent, int Late, int Excused)` with `Combine(IEnumerable<AttendanceCounts>)` (`src/Eleven.Domain/Attendance/AttendanceCounts.cs`); `AttendanceSummaryQueryService.GetSummaryAsync(Guid cohortId, DateTimeOffset? from, DateTimeOffset? to, int page, int pageSize, string? sort, CancellationToken ct)` (`src/Eleven.Infrastructure/Catalog/Attendance/AttendanceSummaryQueryService.cs`). |
| F5 | M5 `OverdueEnrollmentQueryService` & `AcademyDate` | `OverdueEnrollmentQueryService` (`src/Eleven.Infrastructure/Catalog/Enrollments/OverdueEnrollmentQueryService.cs`) uses `AcademyDate.Today(now, tz)` + `EF.Functions.DateDiffDay(i.DueDate, today)`. `AcademyDate` (`src/Eleven.Domain/Enrollments/AcademyDate.cs`) only has `DateOnly Today(DateTimeOffset utcNow, TimeZoneInfo tz)` (no `DateOnly` <-> `DateTimeOffset` range helper yet). |
| F6 | `AddCatalogServices()` namespace & `ILanguageContext` | `AddCatalogServices()` (`src/Eleven.Infrastructure/Catalog/CatalogServiceCollectionExtensions.cs`) scans `Eleven.Infrastructure.Catalog` and `Eleven.Infrastructure.Catalog.*` (use `Eleven.Infrastructure.Catalog.Reports`). `ILanguageContext` (`src/Eleven.Application/Common/Interfaces/ILanguageContext.cs`): `string Language { get; }`. |

## Domain API (filled by T1)
- `src/Eleven.Domain/Reports/ReportModels.cs`: `RevenueGroupBy { Month = 0, Week = 1 }`, `RevenuePointInput(DateOnly LocalDate, decimal Amount)`, `RevenuePeriodSummary(string PeriodKey, DateOnly PeriodStart, DateOnly PeriodEnd, decimal Revenue, int PaymentCount)`, `CohortFillRateResult(int EnrolledCount, int? Capacity, decimal? FillRatePercentage)`, `EnrollmentStatusCounts(int Active, int Suspended, int Completed, int Cancelled, int Total)`.
- `src/Eleven.Domain/Reports/CohortFillRateCalculator.cs`: `CalculatePercentage(int enrolledCount, int? capacity)` (`decimal?`), `Summarize(int enrolledCount, int? capacity)` (`CohortFillRateResult`).
- `src/Eleven.Domain/Reports/RevenueBucketBuilder.cs`: `Build(IReadOnlyList<RevenuePointInput> points, RevenueGroupBy groupBy)` -> `IReadOnlyList<RevenuePeriodSummary>` (ordered chronologically).
- `src/Eleven.Domain/Reports/EnrollmentReportAggregator.cs`: `BuildCounts(IReadOnlyList<(EnrollmentStatus Status, int Count)> rows)` -> `EnrollmentStatusCounts`.

## Schema & Index Notes (filled by T2)

## Done Log
- T1: Pure domain report calculators (`ReportModels`, `CohortFillRateCalculator`, `RevenueBucketBuilder`, `EnrollmentReportAggregator`) and 12 unit tests in `Eleven.Domain.Tests/Reports/`.

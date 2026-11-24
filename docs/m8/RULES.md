# M8 Rules (read once per task)
Also read `docs/m7/RULES.md` (and the older rules files it chains to: `docs/m6/RULES.md`, `docs/m5/RULES.md`, `docs/m4/RULES.md`, `docs/m3/RULES.md`).

## ONE-WAY WORKFLOW
1. Read `docs/m8/RULES.md`, `docs/m8/CONTEXT.md`, and ONLY the files in the task's READ ONLY list. No directory listings, no repo-wide grep, no exploring.
2. Plan in at most 10 lines. Do not re-plan later.
3. Write each new file ONCE in as few tool calls as possible. Never re-open or re-verify a file you just wrote.
4. Edit existing files ONLY if the task lists them under EDIT. Everything else is add-only. Never edit files created by earlier tasks.
5. Build ONCE: `dotnet build -nologo -v q` (must succeed with 0 warnings). On errors, open only the files named in the errors, fix, rebuild.
6. Migrations only in T2: one `dotnet ef migrations add`, never hand-edit generated files.
7. Tests: run only the new test classes per task (`dotnet test --filter "FullyQualifiedName~<Class>" --no-build --nologo`), fix only failures. Run the full `dotnet test` suite ONCE in T11.
8. Finish: append max 6 lines to `## Done Log` in `docs/m8/CONTEXT.md` (task, new paths worth reusing, new interfaces/helpers, deviations). Commit `feat(m8-tK): <title>`. Reply in max 10 lines.
9. STOP if blocked by an earlier task's code; report the block and do not alter earlier code outside EDIT.

## M8 CONVENTIONS & PERMISSIONS
- Namespace for auto-registration: `Eleven.Infrastructure.Catalog.Evaluations` (auto-scanned by `AddCatalogServices()`).
- Pure domain rules live in `Eleven.Domain/Evaluations/` (no EF, DI, IO, clock, DB). Time always comes from `IDateTimeProvider` and `AcademyDate.Today(dateTimeProvider.UtcNowOffset, academyTimeZone)`.
- NEW permissions (created in T2):
  - `rubrics.manage` — granted to `Admin`, `SuperAdmin`.
  - `evaluations.manage` — granted to `Instructor`, `Admin`, `SuperAdmin`.
- Built-in role grants are inserted ONLY when the permission row is first created in `DbSeeder`.
- Business rule failures return `409 Conflict` with the error codes specified below. Raw text fields (`Comments`, per-criterion `Comment`) are stored without HTML processing.

## M8 AUTHORITATIVE BUSINESS RULES
a) **Rubrics**: A `Course` can have one or more `EvaluationRubric` records (`Name` max 200, `Description` max 1000, `IsActive`). An evaluation uses one active rubric belonging to the cohort's course.
b) **Criteria & locking**: `EvaluationCriterion` belongs to a rubric, has bilingual translations (`ar` required, `en` optional with `ar` fallback via `TranslationExtensions.GetTranslation`), `MaxScore` `decimal(5,2)` with `0 < MaxScore <= 100`, `IsActive`, `DisplayOrder` (`IHasDisplayOrder`). Once any `EvaluationScore` exists for a criterion: it cannot be deleted (`409 Criterion.HasScores`) and `MaxScore` is locked (`409 Criterion.MaxScoreLocked`), though `IsActive`, translations, and `DisplayOrder` remain editable.
c) **Deletion guards (`IDeletionGuard<T>`)**: Course with rubrics -> `409 Course.HasRubrics`; Rubric with evaluations -> `409 Rubric.HasEvaluations`; Criterion with scores -> `409 Criterion.HasScores`.
d) **Evaluations**: `Evaluation` has `CohortId`, `StudentId` (matches `Enrollment.StudentId`), `RubricId`, `EvaluatorUserId` (`string`, max 256, matching M6/M7 user-id string convention), `EvaluationDate` (`DateOnly`, `<= AcademyDate.Today`, `>= Cohort.StartDate`), `Comments` (optional, raw, max 2000), `IsVisible` (default `false` = draft), `PublishedAt` (`DateTimeOffset?`, set ONLY the first time `IsVisible` becomes `true`; never cleared when hidden again), `RowVersion` (`byte[]`). Many evaluations per student over time. No delete endpoint (hide via `IsVisible = false`).
e) **Eligible students**: Only students with `EnrollmentStatus.Active` or `EnrollmentStatus.Completed` in the cohort can be evaluated.
f) **Scores**: `EvaluationScore` has `EvaluationId`, `CriterionId`, `Score` `decimal(5,2)` (`0 <= Score <= Criterion.MaxScore`), `Comment` (optional, raw, max 500).
   - On create: every active criterion of the rubric must be scored; no duplicates; no unknown or inactive criteria.
   - On update: every currently active criterion must be scored; existing scores for now-inactive criteria are preserved untouched if omitted; unknown criteria are rejected.
g) **OverallPercentage**: `MoneyMath.Round2(sum(Score) / sum(Criterion.MaxScore) * 100)` (computed, not stored; `null` if denominator is `0`).
h) **Authorization**:
   - Instructor/Admin endpoints require the permission (`rubrics.manage` or `evaluations.manage`) plus `IInstructorOwnershipService.EnsureCanManageCohortAsync` on evaluation endpoints (`403 Access.NotCohortInstructor`; holders of `cohorts.access.any` bypass). Any instructor of the cohort can create, read, and edit that cohort's evaluations.
   - Student endpoints are `[Authorize]` only, returning ONLY the caller's own evaluations where `IsVisible == true`. Enrollment status and payment status are NOT checked (history stays visible). Accessing another student's or a hidden evaluation by id returns `404`.
i) **Progress endpoint**: Visible evaluations only; one series per criterion with `criterionId`, `criterionName` (request language with `ar` fallback), `maxScore`, and `dataPoints: [{ date, score }]` sorted by `EvaluationDate` asc then `CreatedAt` asc (same-date duplicates kept). Optional filters: `cohortId`, `from`, `to`.

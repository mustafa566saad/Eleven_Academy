# M8 – Evaluation System

This document describes the Rubric-Based Evaluation System delivered in Milestone 8 (`M8-T0` through `M8-T11`).

---

## 1. Business Rules

1. **Rubrics**: Each `Course` may have one or more `EvaluationRubric` records (`Name` max 200, `Description` max 1000, `IsActive`). An evaluation must reference an active rubric belonging to the cohort's course (`409 Rubric.CourseMismatch`, `409 Rubric.Inactive`, `409 Rubric.NoActiveCriteria`).
2. **Criteria & Locking**: `EvaluationCriterion` belongs to a rubric, implements `IHasDisplayOrder` (scoped atomic reorder per rubric), has `MaxScore` (`decimal(5,2)`, `0 < MaxScore <= 100`, max 2 decimals), `IsActive`, and bilingual `EvaluationCriterionTranslation` (`ar` required, `en` optional with `ar` fallback). Once any non-deleted evaluation has an `EvaluationScore` for a criterion:
   - Deleting the criterion is blocked (`409 Criterion.HasScores`).
   - Changing `MaxScore` is blocked (`409 Criterion.MaxScoreLocked`), while `IsActive`, translations, and `DisplayOrder` remain editable.
3. **Deletion Guards (`IDeletionGuard<T>`)**:
   - `CourseHasRubricsGuard` (`IDeletionGuard<Course>`) → `409 Course.HasRubrics`
   - `RubricHasEvaluationsGuard` (`IDeletionGuard<EvaluationRubric>`) → `409 Rubric.HasEvaluations`
   - `CriterionHasScoresGuard` (`IDeletionGuard<EvaluationCriterion>`) → `409 Criterion.HasScores`
4. **Evaluation Lifecycle & Eligibility**:
   - Students are eligible iff they hold `EnrollmentStatus.Active` or `EnrollmentStatus.Completed` in the cohort (`409 Evaluation.StudentNotEligible`).
   - `EvaluationDate` (`DateOnly`) must satisfy `Cohort.StartDate <= EvaluationDate <= AcademyDate.Today` (`409 Evaluation.InvalidDate`).
   - Multiple evaluations per student/cohort on the same or different dates are allowed.
   - `Comments` (max 2000) and per-criterion `Comment` (max 500) are stored raw without HTML encoding.
   - No delete endpoint exists; evaluations can be hidden via `isVisible = false`.
   - Optimistic concurrency uses `RowVersion` (`byte[]`, Base64 on DTOs) → `409 Evaluation.ConcurrencyConflict`.
5. **Score Merging**:
   - On create (`POST`): every active criterion must be scored; unknown, duplicate, or inactive criteria are rejected (`400 ValidationProblemDetails`).
   - On update (`PUT`): every currently active criterion must be scored; existing scores for now-inactive criteria are preserved untouched if omitted; unknown or newly targeted inactive criteria are rejected.
6. **Visibility & `PublishedAt`**:
   - Default `IsVisible = false` (draft, `PublishedAt = null`).
   - `PublishedAt` is set **only** the first time `IsVisible` transitions to `true` (`JustPublished = true`) and is never cleared when hidden again (`IsVisible = false`) or overwritten on republish.
7. **Overall Percentage Formula**:
   $$\text{OverallPercentage} = \text{Round2}\!\left(\frac{\sum \text{Score}}{\sum \text{Criterion.MaxScore}} \times 100\right)$$
   Computed on read/write (not stored) using `MoneyMath.Round2` (`MidpointRounding.AwayFromZero`); returns `null` when the denominator is `0`.

   **Worked example**: Criterion 1 scored `7 / 10`, Criterion 2 scored `14 / 20`, plus a preserved inactive Criterion 3 scored `5 / 6`:
   - Sum of scores = `7 + 14 + 5 = 26`
   - Sum of max scores = `10 + 20 + 6 = 36`
   - `Round2((26 / 36) * 100)` = `Round2(72.2222...)` = **`72.22%`**.

---

## 2. Endpoints

### Admin (`[Authorize]`, `[HasPermission(Permissions.RubricsManage)]`)
| Method | Route | Purpose |
|---|---|---|
| `GET` | `/api/v1/admin/courses/{courseId:guid}/rubrics` | List rubrics for a course (`?isActive=` optional, newest first) |
| `POST` | `/api/v1/admin/courses/{courseId:guid}/rubrics` | Create rubric (`201 Created`) |
| `GET` | `/api/v1/admin/rubrics/{id:guid}` | Get rubric detail with `criteriaCount` |
| `PUT` | `/api/v1/admin/rubrics/{id:guid}` | Update rubric metadata & `isActive` |
| `DELETE` | `/api/v1/admin/rubrics/{id:guid}` | Soft-delete rubric (guarded by `Rubric.HasEvaluations`) |
| `GET` | `/api/v1/admin/rubrics/{rubricId:guid}/criteria` | List criteria ordered by `DisplayOrder` with translations & `hasScores` |
| `POST` | `/api/v1/admin/rubrics/{rubricId:guid}/criteria` | Create criterion with next scoped `DisplayOrder` (`201 Created`) |
| `GET` | `/api/v1/admin/criteria/{id:guid}` | Get criterion detail with translations & `hasScores` |
| `PUT` | `/api/v1/admin/criteria/{id:guid}` | Update criterion (`MaxScore` locked if scored → `409 Criterion.MaxScoreLocked`) |
| `DELETE` | `/api/v1/admin/criteria/{id:guid}` | Soft-delete criterion (guarded by `Criterion.HasScores`) |
| `PUT` | `/api/v1/admin/rubrics/{rubricId:guid}/criteria/reorder` | Atomic scoped reorder via `IDisplayOrderReorderer` |

### Instructor (`[Authorize]`, `[HasPermission(Permissions.EvaluationsManage)]` + `IInstructorOwnershipService`; `cohorts.access.any` bypasses ownership)
| Method | Route | Purpose |
|---|---|---|
| `GET` | `/api/v1/instructor/cohorts/{cohortId:guid}/rubrics` | Active rubrics & active criteria (lang-resolved with `ar` fallback) |
| `GET` | `/api/v1/instructor/cohorts/{cohortId:guid}/students` | Distinct `Active`/`Completed` students ordered by display name |
| `POST` | `/api/v1/instructor/evaluations` | Create draft or published evaluation (`201 Created`) |
| `PUT` | `/api/v1/instructor/evaluations/{id:guid}` | Update evaluation, preserve omitted inactive scores, Base64 `rowVersion` concurrency |
| `GET` | `/api/v1/instructor/cohorts/{cohortId:guid}/evaluations` | Paginated cohort evaluations (`studentId`, `rubricId`, `isVisible`, `from`, `to`) |
| `GET` | `/api/v1/instructor/evaluations/{id:guid}` | Evaluation detail with lang-resolved criterion names & `rowVersion` |

### Student (`[Authorize]` only; caller's own `IsVisible == true` evaluations; no enrollment/payment status blocking)
| Method | Route | Purpose |
|---|---|---|
| `GET` | `/api/v1/me/evaluations` | Paginated visible evaluation history (`cohortId`, `from`, `to`); omits `rowVersion` & `evaluatorUserId` |
| `GET` | `/api/v1/me/evaluations/{id:guid}` | Visible evaluation detail (`404` if missing, hidden, or foreign) |
| `GET` | `/api/v1/me/evaluations/progress` | Chart-ready per-criterion time series (`cohortId`, `from`, `to`) via `ProgressBuilder` |

---

## 3. Permissions & One-Time Seeding

| Permission | SuperAdmin / Admin | Instructor | Student |
|---|:---:|:---:|:---:|
| `rubrics.manage` | Granted | — | — |
| `evaluations.manage` | Granted | Granted | — |

Built-in role grants are inserted by `DbSeeder` **only** when a permission row is first created; subsequent re-seeds never restore manually revoked permissions.

---

## 4. M9 Notification Hook

Both `CreateEvaluationService` (`CreateAsync`) and `UpdateEvaluationService` (`UpdateAsync`) compute visibility via `EvaluationRules.ApplyVisibility(...)`, which returns `VisibilityTransitionResult.JustPublished == true` **strictly once** when an evaluation transitions from unpublished (`PublishedAt == null`) to visible (`IsVisible == true`). M9 will attach student evaluation-published notifications at the `// M9 Notification Hook: if (vis.JustPublished) ...` hook immediately after `SaveChangesAsync`.

---

## 5. Deviations from `docs/03-domain-model.md` & `docs/05-roadmap.md`

- **`Evaluation.StudentId`** (`Guid`, matching `Enrollment`/`Submission`/`AttendanceRecord`) is used instead of `StudentUserId`.
- **`Evaluation.EvaluatorUserId`** is stored as `string` (max 256, consistent with M6/M7 auditing fields) instead of a `Guid` FK.
- **`MaxScore` and `Score`** use `decimal(5,2)` (`0 < MaxScore <= 100`, `0 <= Score <= MaxScore`) rather than integers, and `EvaluationScore` includes an optional per-criterion `Comment` (max 500).
- **`Evaluation`** uses a single `Comments` field (max 2000) instead of separate `Strengths`/`Weaknesses`/`Notes`/`Recommendations` columns, and adds `PublishedAt` (`DateTimeOffset?`) and `RowVersion` (`byte[]`, Base64 on instructor DTOs).
- **Additional endpoints** beyond the roadmap's minimal list: instructor lookups (`/rubrics`, `/students`), instructor list/detail (`/cohorts/{id}/evaluations`, `/evaluations/{id}`), student detail (`/me/evaluations/{id}`), and deletion guards (`Course.HasRubrics`, `Rubric.HasEvaluations`, `Criterion.HasScores`).

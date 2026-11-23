# M6 — Student Portal (Materials, Assignments, Submissions & Grading)

This document summarizes the M6 implementation: endpoints, authorization layers, upload policy and configuration, late-penalty calculation, reuse patterns for M7/M8, and hooks for M9 notifications.

---

## 1. Endpoints

### Admin (Instructor–User Link)
| Method | Route | Permission | Notes |
|--------|-------|------------|-------|
| `PUT` | `/api/v1/admin/instructors/{id:guid}/user` | `instructors.write` | Body `{ userId }`. Links active `Instructor`-role user 1-to-1 (`409` on conflict). |
| `DELETE` | `/api/v1/admin/instructors/{id:guid}/user` | `instructors.write` | Unlinks user from instructor profile. |

### Instructor / Admin — Materials
| Method | Route | Permission | Notes |
|--------|-------|------------|-------|
| `POST` | `/api/v1/instructor/cohorts/{cohortId:guid}/materials` | `materials.manage` | Multipart (`title`, `description?`, `type`, `file`). Category `Materials`, folder `private/materials/{cohortId}`. `[UploadRequestLimit(Materials)]`. Returns `201`. |
| `GET` | `/api/v1/instructor/cohorts/{cohortId:guid}/materials` | `materials.manage` | Paginated, ordered by `DisplayOrder`, `CreatedAt`. Each item includes `fileUrl` (`/api/v1/files/{key}`). |
| `PUT` | `/api/v1/instructor/materials/{id:guid}` | `materials.manage` | Metadata-only update (`title`, `description`, `type`, `displayOrder`); stored file untouched. |
| `DELETE` | `/api/v1/instructor/materials/{id:guid}` | `materials.manage` | Soft delete in DB, then best-effort physical file deletion. |

### Instructor / Admin — Assignments & Attachments
| Method | Route | Permission | Notes |
|--------|-------|------------|-------|
| `POST` | `/api/v1/instructor/cohorts/{cohortId:guid}/assignments` | `assignments.manage` | `DueDate` must be after now (`IDateTimeProvider`). Defaults `LatePolicy` to `Accept`. Validates `MaxScore`, `LateSettings`, `MaxAttempts` (`1..20` or `null`). |
| `GET` | `/api/v1/instructor/cohorts/{cohortId:guid}/assignments` | `assignments.manage` | Paginated; optional `filter=upcoming|past` by `DueDate`. |
| `GET` | `/api/v1/instructor/assignments/{id:guid}` | `assignments.manage` | Detail including read-only `attachments` with `/api/v1/files/{key}` URLs. |
| `PUT` | `/api/v1/instructor/assignments/{id:guid}` | `assignments.manage` | Rejects `MaxScore` below any already graded submission score (`Assignment.MaxScoreBelowGraded`). Lowering `MaxAttempts` below existing attempts is allowed. |
| `DELETE` | `/api/v1/instructor/assignments/{id:guid}` | `assignments.manage` | Runs all `IDeletionGuard<Assignment>` (`AssignmentHasSubmissionsGuard` returns `409 Assignment.HasSubmissions`). Soft-deletes assignment + attachments and deletes files best-effort. |
| `POST` | `/api/v1/instructor/assignments/{id:guid}/attachments` | `assignments.manage` | Multipart (`file`). Category `AssignmentAttachments`, folder `private/assignments/{assignmentId}`. `409 Assignment.TooManyAttachments` at `MaxFiles`. |
| `DELETE` | `/api/v1/instructor/assignments/{id:guid}/attachments/{attachmentId:guid}` | `assignments.manage` | Soft-deletes attachment and removes stored file best-effort. |

### Instructor / Admin — Submissions & Grading
| Method | Route | Permission | Notes |
|--------|-------|------------|-------|
| `GET` | `/api/v1/instructor/assignments/{id:guid}/submissions` | `submissions.grade` | Paginated; defaults to latest attempt per student (`attempts=latest|all`), filters `graded=true|false`, `late=true|false`. |
| `GET` | `/api/v1/instructor/submissions/{id:guid}` | `submissions.grade` | Detail with `attemptNumber`, `responseText`, attachment URLs, and `earlierAttempts` (newest first). |
| `PATCH` | `/api/v1/instructor/submissions/{id:guid}/grade` | `submissions.grade` | Body `{ score, feedback? }`. Refuses non-latest attempt (`409 Grading.NotLatestAttempt`). Computes penalty from current assignment late settings; `RowVersion` conflict returns `409 Grading.ConcurrencyConflict`. |

### Student (`/api/v1/me/...`, `[Authorize]` only)
| Method | Route | Notes |
|--------|-------|-------|
| `GET` | `/api/v1/me/cohorts/{cohortId:guid}/materials` | Paginated materials for an enrolled cohort (`403` access codes unless `Allowed`). |
| `GET` | `/api/v1/me/cohorts/{cohortId:guid}/assignments` | Paginated assignments ordered soonest `DueDate` first, with `attachments` and `mySubmission` (latest attempt summary + `attemptsUsed`, `maxAttempts`, `canResubmit`; `finalScore` only when `Graded`). |
| `POST` | `/api/v1/me/assignments/{id:guid}/submissions` | Multipart (`responseText?`, `files[]`). Category `SubmissionAttachments`, folder `private/submissions/{assignmentId}/{studentId}`. Resubmission allowed until graded (`409 Submission.Locked`) or `MaxAttempts` reached (`409 Submission.MaxAttemptsReached`). Unique-index race returns `409 Submission.ConcurrentAttempt` and cleans up files. |
| `GET` | `/api/v1/me/assignments/{id:guid}/submissions` | Own attempt history for the assignment, newest first; grading fields hidden until `Graded`. |
| `GET` | `/api/v1/me/submissions/{id:guid}` | Single own attempt detail (`404` if owned by another student); grading fields null until `Graded`. |

### Private File Downloads (`/api/v1/files/{**key}`)
- `private/materials/*` — `MaterialFileAccessRule`: exact non-deleted `Material.FileKey`; allowed for enrolled `Allowed` student or cohort instructor.
- `private/assignments/*` — `AssignmentAttachmentFileAccessRule`: exact non-deleted `AssignmentAttachment.FileKey` + non-deleted `Assignment`; allowed for enrolled `Allowed` student or cohort instructor.
- `private/submissions/*` — `SubmissionAttachmentFileAccessRule`: exact non-deleted `SubmissionAttachment.FileKey` + non-deleted `Submission` + `Assignment`; allowed for the **owning** student (when `Allowed` for cohort) or cohort instructor.
- All private downloads return `Content-Disposition: attachment`, `X-Content-Type-Options: nosniff`, and `Cache-Control: private, no-store`.

---

## 2. Authorization Layers

1. **Authentication & Permission Policy**:
   - Instructor/Admin endpoints require `[Authorize]` + `[HasPermission(...)]` (`materials.manage`, `assignments.manage`, `submissions.grade`, `instructors.write`).
   - Student endpoints require `[Authorize]` only; identity always comes from `ICurrentUserService.UserId`.
2. **Cohort Scope**:
   - **Instructors**: `IInstructorOwnershipService.EnsureCanManageCohortAsync(cohortId)` passes when the user holds `cohorts.access.any` (Admin / SuperAdmin bypass) OR is linked (`Instructor.UserId`) to an active, non-deleted `Instructor` assigned to the cohort's course (`CourseInstructor`). Otherwise `403 Access.NotCohortInstructor`.
   - **Students**: `IEnrollmentAccessService.CheckAsync(studentId, cohortId)` must return `AccessDecision.Allowed`. Otherwise `403` with `Access.NotEnrolled`, `Access.NotActive`, or `Access.PaymentOverdue` (payment blocking is controlled by `SiteSetting` `EnforcePaymentBlock`, seeded `"false"`).
3. **Resource Ownership**:
   - Addressing another student's submission by ID (`GET /api/v1/me/submissions/{id}`) returns `404 Submission.NotFound`.
4. **File Authorization**:
   - Never parse IDs from storage keys. Every `IFileAccessRule` queries the exact non-deleted `FileKey` in SQL Server and delegates to `IEnrollmentAccessService` / `IInstructorOwnershipService`.

---

## 3. Upload Policy & Config Keys

Configured in `src/Eleven.Api/appsettings.json` and validated at host startup by `UploadPolicyOptionsValidator` (rejects non-positive limits or forbidden extensions like `.exe`, `.html`, `.svg`, `.js`, `.php`, `.bat`):

| Config Section | Allowed Extensions | `MaxBytes` | `MaxFiles` |
|----------------|--------------------|------------|------------|
| `Uploads:Materials` | `.pdf`, `.docx`, `.pptx`, `.xlsx`, `.txt`, `.zip`, `.png`, `.jpg`, `.webp`, `.mp4` | `52428800` (50 MB) | `1` |
| `Uploads:AssignmentAttachments` | `.pdf`, `.docx`, `.pptx`, `.xlsx`, `.txt`, `.zip`, `.png`, `.jpg`, `.webp` | `26214400` (25 MB) | `10` |
| `Uploads:SubmissionAttachments` | `.pdf`, `.docx`, `.pptx`, `.xlsx`, `.txt`, `.zip`, `.png`, `.jpg`, `.webp` | `10485760` (10 MB) | `5` |
| `FileStorage:MaxFileSizeBytes` | Upper storage cap | `52428800` (50 MB) | — |
| `FileStorage:AllowedExtensions` | Includes `.txt` alongside images, documents, `.zip`, `.mp4` | — | — |

- `IUploadService` (`UploadService`) validates in order: `private/` folder prefix, sanitized filename (path chars, quotes, CR/LF stripped, max 200 chars), category extension allowlist, streaming byte count `<= MaxBytes` while copying to temp storage, and `DocumentSignatureValidator` magic bytes (`%PDF-`, PNG/JPG/WebP, `PK\x03\x04`, OOXML `[Content_Types].xml` via `ZipArchive` entry names without extraction, no NUL bytes in first 8 KB for `.txt`, `ftyp` at offset 4 for `.mp4`).
- `UploadRequestLimitAttribute(UploadCategory)` sets `IHttpMaxRequestBodySizeFeature.MaxRequestBodySize` and `FormOptions.MultipartBodyLengthLimit` to `MaxBytes * MaxFiles + 1 MB` overhead before model binding reads the body.
- Upload order: save file(s) before DB write; delete saved file(s) if DB write fails; after DB soft delete, delete stored file(s) best-effort.

---

## 4. Late-Penalty Formula & Worked Example

Pure domain rules live in `src/Eleven.Domain/Assignments/LateRules.cs`:

- **On time**: `SubmittedAt <= DueDate` (UTC instant comparison, inclusive).
- **Days late**:
  - `0` when on time.
  - Otherwise `max(1, ceil((SubmittedAt - DueDate) / 24h))`.
- **Penalty percent**:
  - `0` unless `LatePolicy == AcceptWithPenalty` and `IsLate`.
  - Otherwise `min(PenaltyPercentPerDay * DaysLate, MaxPenaltyPercent)`.
- **Final score**:
  - `MoneyMath.Round2(max(0, Score * (1 - PenaltyPercent / 100)))` (`MidpointRounding.AwayFromZero`).

**Worked Example**:
- Assignment: `DueDate = 2026-12-01T12:00:00Z`, `MaxScore = 100`, `LatePolicy = AcceptWithPenalty`, `PenaltyPercentPerDay = 10%`, `MaxPenaltyPercent = 30%`.
- Student submits at `2026-12-03T00:00:00Z` (`+36 hours` = `1.5 days` after due date).
- `DaysLate = ceil(1.5) = 2`.
- `PenaltyPercent = min(10% * 2, 30%) = 20%`.
- Instructor awards raw `Score = 80`:
  - `FinalScore = Round2(80 * (1 - 0.20)) = 64.00`.
- If the student had submitted `+10 days` late with raw `Score = 100`:
  - `PenaltyPercent = min(10% * 10, 30%) = 30%` (capped).
  - `FinalScore = Round2(100 * (1 - 0.30)) = 70.00`.

---

## 5. Reuse of `IInstructorOwnershipService` in M7 & M8

`IInstructorOwnershipService` (`src/Eleven.Application/Common/Interfaces/IInstructorOwnershipService.cs`) provides:
- `Task<bool> IsInstructorOfCohortAsync(Guid userId, Guid cohortId, CancellationToken ct = default)`
- `Task<Result> EnsureCanManageCohortAsync(Guid cohortId, CancellationToken ct = default)`

- **M7 (Attendance)**: Every instructor attendance endpoint (`PUT /api/v1/instructor/sessions/{sessionId}/attendance`, `PATCH /api/v1/instructor/attendance/{id}`) resolves the session's `CohortId` and calls `EnsureCanManageCohortAsync(cohortId, ct)`. Admins holding `cohorts.access.any` automatically bypass ownership; non-cohort instructors receive `403 Access.NotCohortInstructor`.
- **M8 (Evaluations / Grading Summaries)**: Any cohort-level evaluation or instructor review endpoint calls `EnsureCanManageCohortAsync(cohortId, ct)` identically without duplicating `CourseInstructor` / `Instructor.UserId` / `IsActive` / `!IsDeleted` queries.

---

## 6. M9 Notification Hooks

Two natural event integration points exist in M6 for M9 (Announcements & Notifications):

1. **Assignment Created** (`AssignmentService.CreateAsync` in `src/Eleven.Infrastructure/Catalog/Assignments/AssignmentService.cs`):
   - Triggered right after `await dbContext.SaveChangesAsync(ct)` succeeds.
   - Payload for M9: `AssignmentId`, `CohortId`, `Title`, `DueDate` — M9 can enqueue notifications/emails to all `Active` enrolled students in `CohortId`.
2. **Submission Graded** (`GradingService.GradeAsync` in `src/Eleven.Infrastructure/Catalog/Submissions/GradingService.cs`):
   - Triggered right after `await dbContext.SaveChangesAsync(ct)` succeeds (including on re-grade, or distinguishing initial grade vs re-grade).
   - Payload for M9: `SubmissionId`, `AssignmentId`, `StudentId`, `FinalScore`, `MaxScore`, `GradedAt` — M9 notifies the owning student that their grade and feedback are available.

---

## 7. Deviations from Roadmap & Default Rules

1. **Resubmission enabled (Correction C1 / T1, T2, T7, T9, T10, T11, T13)**: Overrides RULES default 3 ("one submission, no resubmission"). Submissions store `AttemptNumber >= 1`, Assignments support nullable `MaxAttempts` (`1..20` or unlimited), resubmission is allowed until the latest attempt is graded (`409 Submission.Locked`) or `MaxAttempts` reached (`409 Submission.MaxAttemptsReached`), and `GET /api/v1/me/assignments/{id}/submissions` (`MeSubmissionHistoryController`) was added.
2. **Payment blocking off by default (Correction C2)**: `SiteSetting` `EnforcePaymentBlock` defaults to `"false"` (seeded in M5-P1); overdue blocking (`403 Access.PaymentOverdue`) applies only when `"true"`.
3. **Default `LatePolicy` on create (Correction C3)**: Omitting `LatePolicy` defaults to `LatePolicy.Accept` (no score deduction).
4. **M6-T12 skipped**: Explicitly omitted per user instruction (`T12` not implemented).
5. **`FileStorage:MaxFileSizeBytes` raised to 50 MB**: Raised from 10 MB to 50 MB (`52428800`) in `appsettings.json` (with user approval) so `LocalFileStorage.SaveAsync` supports `Uploads:Materials` (50 MB) and `Uploads:AssignmentAttachments` (25 MB).
6. **`Instructor` entity unchanged**: `Instructor.UserId` already existed from M2/M3 (FACT F1 = Yes).

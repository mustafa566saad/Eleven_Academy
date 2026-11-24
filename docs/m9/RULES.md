# M9 Rules (read once per task)
Also read `docs/m8/RULES.md` (and the older rules files it chains to: `docs/m7/RULES.md`, `docs/m6/RULES.md`, `docs/m5/RULES.md`, `docs/m4/RULES.md`, `docs/m3/RULES.md`).

## ONE-WAY WORKFLOW
1. Read `docs/m9/RULES.md`, `docs/m9/CONTEXT.md`, and ONLY the files in the task's READ ONLY list. No directory listings, no repo-wide grep, no exploring.
2. Plan in at most 10 lines. Do not re-plan later.
3. Write each new file ONCE in as few tool calls as possible. Never re-open or re-verify a file you just wrote.
4. Edit existing files ONLY if the task lists them under EDIT. Everything else is add-only. Never edit files created by earlier tasks.
5. Build ONCE: `dotnet build -nologo -v q` (must succeed with 0 warnings). On errors, open only the files named in the errors, fix, rebuild.
6. Migrations only in T2: one `dotnet ef migrations add`, never hand-edit generated files.
7. Tests: run only the new test classes per task (`dotnet test --filter "FullyQualifiedName~<Class>" --no-build --nologo`), fix only failures. Run the full `dotnet test` suite ONCE in T10.
8. Finish: append max 6 lines to `## Done Log` in `docs/m9/CONTEXT.md` (task, new paths worth reusing, new interfaces/helpers, deviations). Commit `feat(m9-tK): <title>`. Reply in max 10 lines.
9. STOP if blocked by an earlier task's code; report the block and do not alter earlier code outside EDIT.

## M9 CONVENTIONS
- Namespace for auto-registration: `Eleven.Infrastructure.Catalog.Notifications` (auto-scanned by `AddCatalogServices()`).
- Pure domain rules live in `Eleven.Domain/Notifications/` (no EF, DI, IO, clock, DB). Time always comes from `IDateTimeProvider` and `AcademyDate.Today(dateTimeProvider.UtcNowOffset, academyOptions.Value.GetTimeZoneInfo())`.
- Permissions: reuse existing `announcements.read`, `announcements.write`, `announcements.delete` (already in `Permissions.cs` and `DbSeeder.cs`).
- Never log PII (email addresses, names, phones) in notification/email logs — log ONLY `UserId`, `NotificationId`, `Type`.

## M9 AUTHORITATIVE BUSINESS RULES
a) **`Announcement`**: `Title` (max 200), `Body` (max 4000, raw text), `AudienceType` (`All`, `Cohort`, `Role`), `AudienceCohortId` (`Guid?`, required iff `Cohort`), `AudienceRoleName` (`string?`, max 100, required iff `Role`), `IsPublished` (default `false`), `PublishedAt` (`DateTimeOffset?`), `ISoftDeletable`, `IAuditable`. Drafts can be edited; once published, editing or re-publishing returns `409 Announcement.AlreadyPublished`. Soft-deleting a published announcement hides it from student/admin lists (does not delete already-sent notifications).
b) **`Notification`**: `UserId` (FK -> `ApplicationUser`, `Restrict`), `Title` (max 200), `Message` (max 1000), `Type` (enum/string: `AnnouncementPublished`, `EvaluationPublished`, `AssignmentCreated`, `SubmissionGraded`, `InstallmentDueSoon`, `InstallmentOverdue`), `RelatedEntityId` (`Guid?`), `IsRead` (default `false`), `ReadAt` (`DateTimeOffset?`), `CreatedAt` (`DateTimeOffset`). Not soft-deleted.
c) **Student endpoints (`/api/v1/me/...`, `[Authorize]` only, identity from `ICurrentUserService.UserId`)**:
   - `GET /api/v1/me/notifications` (paginated, ordered by `IsRead asc`, `CreatedAt desc` — unread first; optional `?isRead=true|false`; includes `unreadCount`).
   - `PATCH /api/v1/me/notifications/{id:guid}/read` (marks own notification read; idempotent; `404` if not found or belongs to another user).
   - `POST /api/v1/me/notifications/read-all` (marks all own unread notifications read in one `ExecuteUpdateAsync`).
   - `GET /api/v1/me/announcements` (paginated, published only, relevant to caller: `All`, or `Cohort` where caller has `Active`/`Completed` enrollment, or `Role` matching caller's roles; ordered by `PublishedAt desc`).
d) **Delivery & failure isolation**: `INotificationSender` persists in-app `Notification` rows first, then sends emails via `IEmailService`. Email failures MUST be caught and logged (logging ONLY `UserId`, `NotificationId`, `Type` — NEVER email address or PII) and MUST NEVER fail or roll back the primary business operation (publishing announcement, creating assignment, grading submission, publishing evaluation).
e) **Triggers (in-app + email)**:
   - Announcement published -> active non-deleted users in target audience.
   - Evaluation published (`JustPublished == true` in M8 create/update) -> evaluated student.
   - Assignment created (M6) -> active enrolled students in the assignment's cohort.
   - Submission graded (M6) -> submitting student.
   - Installment due within N days (`Notifications:DueSoonLeadDays`, default `3`, `Pending`, `PaidAmount < Amount`, `Active`/`Suspended` enrollment) -> student, deduplicated per `(Type, RelatedEntityId, UserId)`.
   - Installment overdue (persisted `Status == Overdue`, `PaidAmount < Amount`, `Active`/`Suspended` enrollment) -> student, deduplicated per `(Type, RelatedEntityId, UserId)`.
f) **Background job**: `InstallmentNotificationHostedService` (`BackgroundService` + `PeriodicTimer`), controlled by `Notifications:InstallmentJobEnabled` (default `true`; MUST be `"false"` in `CustomWebApplicationFactory`), interval `Notifications:IntervalHours` (default `24`).

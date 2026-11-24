# M9 – Announcements & Notifications

This document describes the Announcements, In-App Notifications, SMTP Email Delivery, and Installment Reminder system delivered in Milestone 9 (`M9-T0` through `M9-T10`).

---

## 1. Business Rules

1. **Announcement Lifecycle & Audiences**:
   - `Announcement` stores `Title` (max 200), `Body` (max 4000, raw text), `AudienceType` (`All`, `Cohort`, `Role`), `AudienceCohortId` (`Guid?`, required iff `Cohort` and must reference an existing cohort → `404 Announcement.TargetNotFound`), `AudienceRoleName` (`string?`, max 100, required iff `Role` and must reference an existing role → `404 Announcement.TargetNotFound`), `IsPublished` (default `false`), `PublishedAt` (`DateTimeOffset?`), `ISoftDeletable`, and `IAuditable`.
   - Invalid audience combinations (e.g., `All` with cohort/role set, `Cohort` without `AudienceCohortId`, `Role` without `AudienceRoleName`) return `400` / `Announcement.InvalidAudience`.
   - Drafts (`IsPublished == false`) may be updated freely. Once published, editing or re-publishing returns `409 Announcement.AlreadyPublished`.
   - Soft-deleting an announcement hides it from admin and student feeds without deleting already-dispatched `Notification` rows.
2. **Notifications**:
   - `Notification` stores `UserId` (FK → `ApplicationUser`, `Restrict`), `Title` (max 200), `Message` (max 1000), `Type` (`AnnouncementPublished`, `EvaluationPublished`, `AssignmentCreated`, `SubmissionGraded`, `InstallmentDueSoon`, `InstallmentOverdue`), `RelatedEntityId` (`Guid?`), `IsRead` (default `false`), `ReadAt` (`DateTimeOffset?`), and `CreatedAt` (`DateTimeOffset`). Notifications are not soft-deleted.
   - Student inbox (`GET /api/v1/me/notifications`) is ordered unread-first (`IsRead asc`, `CreatedAt desc`, `Id asc`) and includes `unreadCount`.
   - Single read (`PATCH /api/v1/me/notifications/{id}/read`) is idempotent and returns `404 Notification.NotFound` if the notification does not exist or belongs to another user.
   - Bulk read (`POST /api/v1/me/notifications/read-all`) updates all unread rows for the caller in a single `ExecuteUpdateAsync`.
3. **Failure Isolation & Zero PII Logging**:
   - `INotificationSender` (`NotificationSender`) persists all in-app `Notification` rows in a single batch `SaveChangesAsync`, then dispatches emails via `IEmailService` (`SmtpEmailService` using MailKit).
   - Every email send is wrapped in a `try/catch` that logs only `UserId`, `NotificationId`, and `Type` (never email addresses, names, or phones). SMTP failures never fail or roll back the primary operation.
4. **Installment Reminder Deduplication**:
   - `InstallmentNotificationService.RunAsync` evaluates `AcademyDate.Today(...)` and filters candidates via `InstallmentReminderRules.IsDueSoon` and `InstallmentReminderRules.IsOverdue`.
   - Deduplication is enforced per `(Type, RelatedEntityId, UserId)` using the composite index `(Type, RelatedEntityId, UserId)` on `Notifications`, ensuring repeated runs are 100% idempotent.

---

## 2. Endpoints

### Admin Announcements (`[Authorize]` + `announcements.*` permissions)
| Method | Route | Permission | Purpose |
|---|---|---|---|
| `GET` | `/api/v1/admin/announcements` | `announcements.read` | Paginated list (`?isPublished=`, `?audienceType=`, newest first) |
| `GET` | `/api/v1/admin/announcements/{id:guid}` | `announcements.read` | Get announcement detail (`404 Announcement.NotFound`) |
| `POST` | `/api/v1/admin/announcements` | `announcements.write` | Create draft announcement (`201 Created`) |
| `PUT` | `/api/v1/admin/announcements/{id:guid}` | `announcements.write` | Update draft (`409 Announcement.AlreadyPublished` if published) |
| `DELETE` | `/api/v1/admin/announcements/{id:guid}` | `announcements.delete` | Soft-delete announcement (`204 NoContent`) |
| `POST` | `/api/v1/admin/announcements/{id:guid}/publish` | `announcements.write` | Publish announcement, notify target audience, return `recipientsCount` |

### Student (`/api/v1/me/...`, `[Authorize]` only; identity from `ICurrentUserService.UserId`)
| Method | Route | Purpose |
|---|---|---|
| `GET` | `/api/v1/me/notifications` | Paginated inbox (`?isRead=`, `page`, `pageSize <= 100`), unread-first, includes `unreadCount` |
| `PATCH` | `/api/v1/me/notifications/{id:guid}/read` | Mark own notification read (idempotent; `404` if foreign/missing) |
| `POST` | `/api/v1/me/notifications/read-all` | Mark all own unread notifications read (`204 NoContent`) |
| `GET` | `/api/v1/me/announcements` | Paginated published announcements targeted to caller (`All`, `Active`/`Completed` cohorts, or caller roles; optional `?cohortId=` verified against caller's enrollment) |

---

## 3. Configuration & Test Overrides

| Key | Default (`appsettings.json`) | Notes |
|---|---|---|
| `Smtp:Enabled` | `false` | When `false`, `SmtpEmailService` no-ops without opening a network socket |
| `Smtp:Host` | `""` | Required when `Smtp:Enabled == true` (validated on start via `SmtpOptionsValidator`) |
| `Smtp:Port` | `587` | Must be `1..65535` when enabled |
| `Smtp:UseSsl` | `true` | Uses MailKit `SecureSocketOptions.StartTls` / `Auto` |
| `Smtp:Username` / `Smtp:Password` | `""` | Optional SMTP credentials (stored in user-secrets/env in production) |
| `Smtp:FromAddress` / `Smtp:FromName` | `noreply@eleven.academy` / `Eleven Academy` | Required when enabled |
| `Notifications:InstallmentJobEnabled` | `true` | Controls `InstallmentNotificationHostedService` startup |
| `Notifications:DueSoonLeadDays` | `3` | Validated `>= 1` on start via `NotificationJobOptionsValidator` |
| `Notifications:IntervalHours` | `24` | Validated `>= 1` on start; drives `PeriodicTimer` interval |

**Integration test overrides (`CustomWebApplicationFactory`)**:
- `IEmailService` is replaced with singleton `FakeEmailService` (records `SentEmails` and supports `ShouldThrow = true` for failure-isolation tests).
- `Notifications:InstallmentJobEnabled = "false"` and `Smtp:Enabled = "false"` prevent background timers and real SMTP connections during test runs.

---

## 4. Notification Triggers & Recipient Rules

| Trigger | `NotificationType` | Hook Location | Recipients (all active, non-deleted) |
|---|---|---|---|
| Announcement published | `AnnouncementPublished` | `PublishAnnouncementService.PublishAsync` | `All`: all active users; `Cohort`: `Active` enrolled students; `Role`: users in `AudienceRoleName` |
| Evaluation published | `EvaluationPublished` | `CreateEvaluationService` / `UpdateEvaluationService` (only when `JustPublished == true`) | Evaluated student (`evaluation.StudentId`) |
| Assignment created | `AssignmentCreated` | `AssignmentService.CreateAsync` | Distinct `Active` enrolled students in `assignment.CohortId` |
| Submission graded | `SubmissionGraded` | `GradingService.GradeAsync` | Submitting student (`submission.StudentId`) |
| Installment due soon | `InstallmentDueSoon` | `InstallmentNotificationService.RunAsync` | Student with `Pending` installment, `PaidAmount < Amount`, `today < DueDate <= today + leadDays`, `Active`/`Suspended` enrollment (deduplicated) |
| Installment overdue | `InstallmentOverdue` | `InstallmentNotificationService.RunAsync` | Student with persisted `Overdue` installment, `PaidAmount < Amount`, `Active`/`Suspended` enrollment (deduplicated) |

---

## 5. Deviations from `docs/03-domain-model.md` & `docs/05-roadmap.md`

- **Additional endpoints**: Added `GET /api/v1/me/announcements` (student published-announcements feed with optional `?cohortId=` filter) and `DELETE /api/v1/admin/announcements/{id}` (soft-delete) beyond the roadmap's minimal list.
- **Additional trigger**: Added `SubmissionGraded` notification trigger in M6 `GradingService.GradeAsync` alongside the roadmap's 5 triggers.
- **Separate `INotificationSender` in `Eleven.Application.Notifications.Interfaces`**: Preserved the legacy M1 `Eleven.Application.Common.Interfaces.INotificationSender` stub untouched while introducing the M9 batch/typed `INotificationSender` interface and `NotificationSender` implementation.
- **Optional constructor parameter in `GradingService`**: Added `INotificationSender? notificationSender = null` as the trailing parameter so M6's direct-instantiation concurrency integration test (`InstructorGradingIntegrationTests`) remains unmodified while DI always resolves `NotificationSender`.

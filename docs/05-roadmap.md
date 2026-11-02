# Eleven Academy – Milestone Roadmap

> **Phase A — Backend Only**
> This roadmap covers the full .NET backend implementation. Each milestone builds on the previous. Milestones are designed to be independently deployable and testable.

---

## Milestone Overview

| # | Milestone | Focus Area | Est. Effort |
|---|-----------|------------|-------------|
| M0 | Solution Scaffold & Infrastructure Foundation | DevOps, skeleton | S |
| M1 | Identity & Dynamic RBAC | Auth, permissions | L |
| M2 | Public Content (Site Settings, Gallery, Testimonials, FAQ) | CMS, i18n | M |
| M3 | Courses, Instructors, Cohorts, Sessions | Catalog | L |
| M4 | Pricing, Packages, Discounts | Commerce logic | M |
| M5 | Enrollment & Cash Payments | Finance | L |
| M6 | Student Portal (Materials, Assignments, Submissions) | LMS | L |
| M7 | Attendance | Tracking | S |
| M8 | Evaluation System | Assessment | M |
| M9 | Announcements & Notifications | Comms | M |
| M10 | Admin Dashboard & Reports | Analytics | M |
| M11 | Hardening, Audit Log, Documentation Polish | Prod-readiness | M |

> **Effort key**: S = Small (≤ 1 week), M = Medium (1–2 weeks), L = Large (2–3 weeks)

---

## M0 – Solution Scaffold & Infrastructure Foundation

**Goal**: Working solution structure, CI passes, Docker runs.

### Deliverables

- Solution file (`.sln`) containing all projects:
  - `Eleven.Domain`
  - `Eleven.Application`
  - `Eleven.Infrastructure`
  - `Eleven.Api`
  - `Eleven.Domain.Tests`
  - `Eleven.Application.Tests`
  - `Eleven.Api.IntegrationTests`
- Directory structure matching `docs/02-architecture.md`
- NuGet packages configured across appropriate projects:
  - `FluentValidation.AspNetCore`
  - `Serilog.AspNetCore`, `Serilog.Sinks.File`
  - `Microsoft.EntityFrameworkCore`, `Microsoft.EntityFrameworkCore.SqlServer`, `Microsoft.EntityFrameworkCore.Tools`
  - `Microsoft.AspNetCore.Identity.EntityFrameworkCore`
  - `Microsoft.AspNetCore.Authentication.JwtBearer`
  - `Swashbuckle.AspNetCore` (OpenAPI / Swagger)
  - `Riok.Mapperly`
  - `FluentAssertions`
  - `xunit`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk`
  - `Testcontainers.MsSql`
- `Dockerfile` (multi-stage, non-root user) + `docker-compose.yml` (API + SQL Server services)
- Global exception middleware returning RFC 7807 `ProblemDetails` (no stack trace in production)
- Health check endpoint: `GET /health` (liveness + DB readiness)
- Serilog structured logging — console sink (development) + rolling file sink (configurable path)
- API versioning configured (`/api/v1/` URL segment strategy)
- CORS configured: allow Angular dev origin (`http://localhost:4200`), configurable via `appsettings`
- Rate limiting configured: auth endpoints capped at 5 requests/minute per IP (sliding window)
- Configuration files: `appsettings.json`, `appsettings.Development.json`, user secrets support (`dotnet user-secrets`)
- `Result<T>` and `PagedResult<T>` value types in `Eleven.Domain`
- Common interfaces in `Eleven.Application`:
  - `ICurrentUserService`
  - `IDateTimeProvider`
- Solution builds with zero warnings; all tests green (smoke tests only at this stage)

### Definition of Done

- `dotnet build` exits 0 with no errors
- `docker compose up` starts API and SQL Server; API reports healthy
- `GET /health` returns HTTP 200 with status `{"status":"Healthy"}`
- All test projects discovered and pass

### Estimated Effort

**Small** (≤ 1 week)

---

## M1 – Identity & Dynamic RBAC

**Goal**: Full authentication system and dynamic permission-based authorization.

### Deliverables

- `ApplicationUser` entity extending `IdentityUser<Guid>`
- EF Core Identity `DbContext` (`AppIdentityDbContext`)
- Entities: `Role`, `Permission`, `RolePermission`
- Seed data: built-in roles (`Admin`, `Instructor`, `Student`) with all permission codes pre-populated
- Auth endpoints:
  - `POST /api/v1/auth/register`
  - `POST /api/v1/auth/login`
  - `POST /api/v1/auth/refresh`
  - `POST /api/v1/auth/logout`
- Password reset flow: `POST /api/v1/auth/forgot-password` (send email) + `POST /api/v1/auth/reset-password`
- Email confirmation: `GET /api/v1/auth/confirm-email` + `POST /api/v1/auth/resend-confirmation`
- JWT access token (15-minute lifetime) + rotating refresh token (7-day lifetime, stored hashed)
- `ICurrentUserService` implementation (reads from `HttpContext.User`)
- Permission-based authorization policies registered dynamically from the `Permission` table at startup
- Account lockout: 5 failed attempts triggers 15-minute lockout
- Rate limiting applied to all auth routes
- Admin user-management endpoints:
  - User CRUD (`GET`, `POST`, `PUT`, `DELETE /api/v1/admin/users`)
  - Activate / deactivate user
  - Role assignment
  - Role + permission management
- Super-admin lockout prevention: the last admin with super-admin permission cannot be deactivated
- Unit tests: token generation, permission resolution, lockout logic
- Integration tests: full auth flow (register → confirm → login → refresh → logout), permission enforcement

### Definition of Done

- All auth endpoints return correct status codes and payloads
- A `Student`-role token cannot reach any `Admin`-only endpoint (returns 403)
- Permission table in DB drives access — adding a permission in DB grants access without redeploy
- All new tests green

### Estimated Effort

**Large** (2–3 weeks)

---

## M2 – Public Content (Site Settings, Gallery, Testimonials, FAQ)

**Goal**: All public-facing content is admin-editable and bilingual (Arabic + English).

### Deliverables

- `SiteSetting` + `SiteSettingTranslation` entities + admin CRUD endpoints
- Seed data: default site settings (academy name, about text, hero copy, contact info, social links, working hours)
- `Gallery` entity + admin endpoints: upload, delete, reorder + `GET /api/v1/gallery` (public)
- `Testimonial` + `TestimonialTranslation` + admin CRUD + `GET /api/v1/testimonials` (public, lang-aware)
- `FaqItem` + `FaqItemTranslation` + admin CRUD + `GET /api/v1/faq` (public, lang-aware)
- Language resolution middleware: reads `Accept-Language` header or `?lang=` query param; defaults to `ar`
- `IFileStorage` abstraction in `Eleven.Application`
- `LocalFileStorage` implementation in `Eleven.Infrastructure` (configurable root path via `appsettings`)
- File authorization middleware: `GET /api/v1/files/{key}` — serves file if caller is authorized
- Unit tests: language resolution middleware, local file storage read/write/delete
- Integration tests: bilingual CRUD flows, language switching, file upload and retrieval

### Definition of Done

- Calling `GET /api/v1/faq?lang=ar` returns Arabic content; `?lang=en` returns English content
- Admin can create, update, and delete every content type via API
- All new tests green

### Estimated Effort

**Medium** (1–2 weeks)

---

## M3 – Courses, Instructors, Cohorts, Sessions

**Goal**: Full course catalog management and public browsing API.

### Deliverables

- Entities: `Course`, `CourseTranslation`, `CourseInstructor`
- Entities: `Instructor`, `InstructorTranslation`
- Entities: `Cohort`, `Session`, `Recording`
- Admin CRUD for all entities
- Public endpoints:
  - `GET /api/v1/courses` (list, lang-aware, filterable)
  - `GET /api/v1/courses/{id}` (detail, lang-aware)
  - `GET /api/v1/instructors` (list, lang-aware)
- Cohort capacity tracking: `EnrolledCount` maintained on enrollment changes; reject enrollment when at capacity
- Session types (e.g., Live, Recorded, In-Person) + meeting-link/room fields (schema only; no live integration)
- `Recording` entity with URL/storage-key field (schema only; no upload in M3)
- `DisplayOrder` field on Course, Instructor, Session + reorder admin endpoints
- Thumbnail / photo upload via `IFileStorage` for Course and Instructor
- Unit tests: cohort capacity enforcement, session ordering rules
- Integration tests: CRUD flows, public course listing with language switching

### Definition of Done

- Full course catalog browsable via public API with correct translations
- Cohort capacity is enforced — attempting to enroll beyond capacity returns a business error
- Admin can manage all catalog entities
- All new tests green

### Estimated Effort

**Large** (2–3 weeks)

---

## M4 – Pricing, Packages, Discounts

**Goal**: Flexible pricing engine with a pure, fully-tested calculation service.

### Deliverables

- `PricingPlan` entity: `Full` (one-time) and `Monthly` (installment-based) variants
- `Package` + `PackageCourse` + `PackageTranslation` entities
- `Discount` entity: all discount types (percentage, fixed amount), coupon codes, stacking policy flags, date validity window, per-user usage limit, global usage limit
- `PricingCalculationService` (pure C# in `Eleven.Domain`) — zero DB calls, accepts pricing + discount inputs, returns breakdown
- `POST /api/v1/admin/pricing/calculate` — preview endpoint (validates inputs, calls service, returns breakdown)
- Price snapshotting model: `SnapshotPriceData` (JSON-serializable record stored on Enrollment in M5)
- Admin CRUD for pricing plans, packages, discounts
- Unit tests: every discount type (percentage, fixed), stacking combinations, date validity edge cases, usage limit enforcement, Full vs Monthly plan calculations; target **100% branch coverage** on `PricingCalculationService`

### Definition of Done

- `PricingCalculationService` unit tests cover 100% of business logic branches
- Discount engine handles all documented scenarios correctly
- Admin CRUD endpoints operational
- All new tests green

### Estimated Effort

**Medium** (1–2 weeks)

---

## M5 – Enrollment & Cash Payments

**Goal**: Students can be enrolled; admin can record cash payments through the full lifecycle.

### Deliverables

- `Enrollment` entity with status enum (`Active`, `Suspended`, `Completed`, `Cancelled`)
- `EnrollmentService` in `Eleven.Application`:
  - Validates cohort capacity
  - Snapshots price data (`SnapshotPriceData` JSON)
  - Generates installment schedule
- `Installment` entity with due date, amount, status (`Pending`, `Paid`, `Overdue`, `Waived`)
- `Payment` entity (cash-first; includes gateway-ready fields: `GatewayName`, `GatewayTransactionId`, `GatewayStatus` — nullable)
- Overdue auto-detection: driven by `IDateTimeProvider`; triggered by background job (daily `IHostedService`) or on-demand check
- Grace-day access policy: configured via `SiteSetting.GraceDays`; student retains access for N days after installment is overdue
- Admin endpoints:
  - `POST /api/v1/admin/enrollments` — create enrollment
  - `GET /api/v1/admin/enrollments/{id}/installments` — view schedule
  - `POST /api/v1/admin/enrollments/{id}/payments` — record cash payment
  - `POST /api/v1/admin/payments/{id}/refund` — record refund
- Student endpoints:
  - `GET /api/v1/me/enrollments` — list own enrollments
  - `GET /api/v1/me/enrollments/{id}/installments` — view installment schedule
  - `GET /api/v1/me/payments` — payment history
- Access control: student whose overdue balance exceeds the grace period cannot access cohort sessions / materials
- Unit tests: installment schedule generation, overdue detection logic, balance calculation, grace-day access policy
- Integration tests: full enrollment creation + payment recording flow; access restriction verification

### Definition of Done

- Full cash payment lifecycle operational (enroll → schedule → pay → overdue → block access)
- Grace-day access restriction verified by integration tests
- All new tests green

### Estimated Effort

**Large** (2–3 weeks)

---

## M6 – Student Portal (Materials, Assignments, Submissions)

**Goal**: Students can access course materials and complete assignments with grading.

### Deliverables

- `Material` entity (title, description, file key, material type enum)
- Admin / instructor upload endpoint; student authorized-access endpoint (enrollment check)
- `Assignment` entity: title, description, due date, max score, late-submission policy
- `AssignmentAttachment` entity (instructor-provided files)
- `Submission` entity: student response text, submitted-at timestamp, score, feedback, graded-at
- `SubmissionAttachment` entity (student-uploaded files via `IFileStorage`)
- Instructor endpoints:
  - Create / edit assignment
  - List submissions for an assignment
  - Grade submission (`PATCH /api/v1/instructor/submissions/{id}/grade`)
- Student endpoints:
  - `GET /api/v1/me/cohorts/{cohortId}/assignments` — view assignments
  - `POST /api/v1/me/assignments/{id}/submissions` — submit
  - `GET /api/v1/me/submissions/{id}` — view grade + feedback
- Late policy enforcement: submission after due date is flagged `IsLate = true`; configurable late-penalty logic
- Authorization: student can only access materials and assignments for cohorts they are actively enrolled in
- Unit tests: late policy enforcement, deadline edge cases, grading validation
- Integration tests: full assignment lifecycle (create → submit → grade → view feedback)

### Definition of Done

- End-to-end assignment flow works: instructor creates → student submits → instructor grades → student views result
- Students cannot access materials for cohorts they are not enrolled in (403)
- All new tests green

### Estimated Effort

**Large** (2–3 weeks)

---

## M7 – Attendance

**Goal**: Session attendance tracking with cohort-level summaries.

### Deliverables

- `AttendanceRecord` entity: `StudentId`, `SessionId`, `Status` enum (`Present`, `Absent`, `Late`, `Excused`), `Notes`
- Instructor endpoints:
  - `PUT /api/v1/instructor/sessions/{sessionId}/attendance` — bulk mark attendance
  - `PATCH /api/v1/instructor/attendance/{id}` — update individual record
- Admin endpoints:
  - `GET /api/v1/admin/cohorts/{cohortId}/attendance` — view full attendance grid
  - `PATCH /api/v1/admin/attendance/{id}` — override any record
- Student endpoint:
  - `GET /api/v1/me/cohorts/{cohortId}/attendance` — view own attendance
- Per-cohort summary endpoint: `GET /api/v1/admin/cohorts/{cohortId}/attendance/summary`
  - Returns: present count, absent count, late count, excused count, attendance percentage per student
- Unit tests: summary calculation correctness across all status combinations
- Integration tests: bulk mark → individual update → query summary

### Definition of Done

- Attendance can be marked in bulk or individually
- Summary endpoint returns accurate counts and percentages verified against seeded data
- All new tests green

### Estimated Effort

**Small** (≤ 1 week)

---

## M8 – Evaluation System

**Goal**: Rubric-based evaluations with per-student progress tracking over time.

### Deliverables

- Entities: `EvaluationRubric`, `EvaluationCriterion`, `EvaluationCriterionTranslation`
- Entities: `Evaluation`, `EvaluationScore`
- Admin endpoints: create / edit rubrics and criteria per course
- Instructor endpoints:
  - Create / edit evaluations (restricted to own cohorts' students only)
  - `POST /api/v1/instructor/evaluations`
  - `PUT /api/v1/instructor/evaluations/{id}`
- Student endpoints:
  - `GET /api/v1/me/evaluations` — list evaluations (visibility-filtered by `IsVisible` flag)
  - `GET /api/v1/me/evaluations/progress` — time-series JSON (per-criterion scores over evaluation dates)
- Progress response: `{ criterionId, criterionName, dataPoints: [{date, score}] }` — ready for charting
- Unit tests: visibility rule enforcement, instructor ownership checks, progress data shape correctness
- Integration tests: full evaluation lifecycle (create rubric → create evaluation → score → student views progress)

### Definition of Done

- Instructor can create an evaluation and score students using a rubric
- Student sees their evaluation history and a progress chart payload
- Instructor cannot evaluate students in cohorts they do not own (403)
- All new tests green

### Estimated Effort

**Medium** (1–2 weeks)

---

## M9 – Announcements & Notifications

**Goal**: In-app notifications and email alerts for key platform events.

### Deliverables

- `Announcement` entity: `Title`, `Body`, `PublishedAt`, `AudienceType` (All, Cohort, Role)
- Admin endpoints: create, edit, publish announcement (`POST /api/v1/admin/announcements/{id}/publish`)
- `Notification` entity: `UserId`, `Message`, `Type`, `IsRead`, `CreatedAt`, `RelatedEntityId`
- Student endpoints:
  - `GET /api/v1/me/notifications` — list (paginated, unread first)
  - `PATCH /api/v1/me/notifications/{id}/read`
  - `POST /api/v1/me/notifications/read-all`
- `INotificationSender` abstraction in `Eleven.Application`
- `IEmailService` abstraction + SMTP implementation in `Eleven.Infrastructure` (`MailKit`)
- Notification triggers (create both in-app `Notification` record + send email):
  - New evaluation result published → notify student
  - New assignment created → notify enrolled cohort students
  - Installment due within 3 days → notify student
  - Installment overdue → notify student
  - New announcement published → notify target audience
- Background `IHostedService`: daily check for due/overdue installments, enqueues notifications
- Unit tests: trigger logic (correct recipients, correct message type), background job scheduling correctness
- Integration tests: announcement publish → notification records created + email service called

### Definition of Done

- Publishing an announcement creates `Notification` records for all target users
- Creating an evaluation or assignment triggers correct notifications
- Background job detects overdue installments and sends notifications
- Email service logs SMTP calls verifiable in integration tests
- All new tests green

### Estimated Effort

**Medium** (1–2 weeks)

---

## M10 – Admin Dashboard & Reports

**Goal**: Accurate, performant metrics endpoints for the admin dashboard and reporting.

### Deliverables

- `GET /api/v1/admin/dashboard`
  - Active student count
  - Active enrollment count
  - Total revenue collected (EGP)
  - Outstanding balance (sum of all pending installments)
  - Overdue installment count
  - Cohort fill rates (enrolled / capacity per active cohort)
- `GET /api/v1/admin/reports/revenue?from=&to=&groupBy=month|week`
  - Revenue collected per period for the given date range
- `GET /api/v1/admin/reports/enrollments?from=&to=&courseId=&cohortId=`
  - Enrollment counts grouped by course and/or cohort over time
- `GET /api/v1/admin/reports/attendance?cohortId=`
  - Attendance rate (%) per cohort for the given period
- `GET /api/v1/admin/reports/overdue`
  - Paginated list of overdue installments with student name, contact, enrollment, amount, days overdue
- Unit tests: metric calculations with known inputs (pure calculation helpers)
- Integration tests: seed known data → call endpoints → assert exact values

### Definition of Done

- All dashboard and report endpoints return accurate data
- Integration tests with deterministic seed data confirm correct metric values
- Response times acceptable (< 500 ms on test DB with moderate data volume, aided by indexes from M11)
- All new tests green

### Estimated Effort

**Medium** (1–2 weeks)

---

## M11 – Hardening, Audit Log, Documentation Polish

**Goal**: Production-readiness pass — security, performance, observability, and docs.

### Deliverables

- `AuditLog` entity: `EntityName`, `EntityId`, `Action` (Create/Update/Delete), `ChangedBy`, `OccurredAt`, `OldValues` (JSON), `NewValues` (JSON)
- EF Core `SaveChangesInterceptor` that writes `AuditLog` entries for all admin-initiated writes
- Soft delete query filters enabled globally via `HasQueryFilter(e => !e.IsDeleted)` on all applicable entities
- Security review against OWASP Top 10 basics:
  - Input sanitization verification
  - SQL injection: confirm EF Core parameterized queries used throughout
  - XSS: confirm output encoding / no raw HTML rendering
  - IDOR: confirm resource-ownership checks on all student-scoped endpoints
- Performance pass:
  - Add DB indexes on all FK columns and common filter columns (e.g., `UserId`, `CohortId`, `Status`, `DueDate`)
  - Review all queries for N+1 problems; add `.Include()` or projection queries as needed
- OpenAPI / Swagger polish:
  - XML doc comments on all controller actions and DTO properties
  - Example values on all request/response schemas
  - Auth schemes documented (Bearer JWT)
- `README.md` at repo root:
  - Prerequisites (Docker, .NET SDK version)
  - How to run locally (clone → configure secrets → `docker compose up`)
  - How to run tests (`dotnet test`)
  - How to configure user secrets
- `docs/` updated to reflect any architectural or API changes made during implementation
- Seed script (`SeedDataService`): admin user (credentials from config), sample course, one instructor, one cohort, sample students with enrollments
- All tests green: `dotnet test` reports 0 failed across all three test projects

### Definition of Done

- `dotnet test` — all tests pass (unit + integration)
- Swagger UI fully documents every endpoint with examples and auth
- Audit log records admin create/update/delete operations (verified by integration test)
- Seed script runs on a clean DB and produces usable data
- No known OWASP Top 10 issues in the reviewed areas

### Estimated Effort

**Medium** (1–2 weeks)

---

## Milestone Dependency Graph

```
M0 ──► M1 ──► M2 ──► M3 ──► M4 ──► M5 ──► M6
                                      │      │
                                      │      ▼
                                      │     M7
                                      │      │
                                      └──►  M8 ──► M9 ──► M10 ──► M11
```

> Milestones M6, M7, and M8 all depend on M5 (enrollment must exist). M9 depends on M8 (evaluation triggers). M10 and M11 are final passes that depend on all prior milestones.

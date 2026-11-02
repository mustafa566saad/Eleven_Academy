# Eleven Academy — Functional & Non-Functional Requirements

> **Document status:** Phase A · Living reference  
> **Audience:** Backend engineers, QA, product owner  
> **Last updated:** 2026-10-31

---

## Table of Contents

1. [v1 Functional Requirements (Must Build)](#v1-functional-requirements-must-build)
   1. [Public Content Management](#1-public-content-management)
   2. [Courses & Instructors](#2-courses--instructors)
   3. [Pricing, Discounts & Packages](#3-pricing-discounts--packages)
   4. [Enrollment & Payments](#4-enrollment--payments)
   5. [Accounts & Access Control](#5-accounts--access-control)
   6. [Student Portal](#6-student-portal)
   7. [Evaluation System](#7-evaluation-system)
   8. [Attendance](#8-attendance)
   9. [Materials & Assignments](#9-materials--assignments)
   10. [Announcements & Notifications](#10-announcements--notifications)
   11. [Admin Dashboard Metrics](#11-admin-dashboard-metrics)
   12. [Infrastructure & Cross-Cutting Concerns](#12-infrastructure--cross-cutting-concerns)
2. [Later — Designed-for, Not Built in v1](#later--designed-for-not-built-in-v1)
3. [Non-Functional Requirements](#non-functional-requirements)

---

## v1 Functional Requirements (Must Build)

---

### 1. Public Content Management

**Goal:** Any visitor (unauthenticated) can view the academy's public-facing content. All content is managed by Admin through the API with no code deployment required.

#### Entities / Data

| Section | Bilingual | Admin-editable |
|---------|-----------|----------------|
| Academy info (name, tagline, about) | ✅ | ✅ |
| Hero section (heading, sub-heading, CTA, background image URL) | ✅ | ✅ |
| Gallery (image URL, caption, display order) | ✅ | ✅ |
| Testimonials (author name, role, quote, avatar URL, rating, display order) | ✅ | ✅ |
| FAQ (question, answer, category, display order) | ✅ | ✅ |
| Contact & social settings (phone, email, address, WhatsApp number, Facebook, Instagram, YouTube, TikTok, X/Twitter, Google Maps embed URL) | Partial* | ✅ |
| Feature flags (e.g. `show_gallery`, `show_testimonials`) | — | ✅ |

> *Contact fields are plain strings; address may have bilingual variants.

#### API requirements

- `GET /api/v1/public/*` — fully unauthenticated; returns current published content.
- `PUT /api/v1/admin/site-settings` — admin-only; upserts key-value settings.
- `POST/PUT/DELETE /api/v1/admin/gallery`, `…/testimonials`, `…/faq` — full CRUD for each section.
- Locale-aware: accept `Accept-Language: ar` or `en`; default to `ar` for Egyptian market.
- All responses cached with short TTL (configurable); cache invalidated on admin write.

---

### 2. Courses & Instructors

**Goal:** Admin can fully manage the course catalogue, assign instructors, and schedule cohorts and sessions.

#### Instructor entity

| Field | Notes |
|-------|-------|
| `FullName_Ar`, `FullName_En` | Bilingual display name |
| `Bio_Ar`, `Bio_En` | Bilingual biography |
| `Specialisation` | Free-text or tag list |
| `PhotoUrl` | Profile picture |
| `LinkedUserId` | Optional FK to `AspNetUsers`; links instructor to a login account |
| Soft delete | `IsDeleted`, `DeletedAt` |

#### Course entity

| Field | Notes |
|-------|-------|
| `Name_Ar`, `Name_En` | Bilingual |
| `Description_Ar`, `Description_En` | Bilingual |
| `ThumbnailUrl` | Cover image |
| `Category` / `Tags` | For filtering |
| `InstructorIds` | Many-to-many; a course may have multiple instructors |
| `IsPublished` | Controls public visibility |
| Soft delete | `IsDeleted`, `DeletedAt` |

#### Cohort entity

| Field | Notes |
|-------|-------|
| `CourseId` | FK |
| `Name` | e.g. "Group A – Fall 2026" |
| `StartDate`, `EndDate` | Schedule bounds |
| `MaxCapacity` | Nullable; `null` = unlimited |
| `Status` | Enum: `Upcoming`, `Active`, `Completed`, `Cancelled` |
| Soft delete | ✅ |

#### Session entity

| Field | Notes |
|-------|-------|
| `CohortId` | FK |
| `Title_Ar`, `Title_En` | Bilingual |
| `ScheduledAt` | DateTime (UTC) |
| `DurationMinutes` | Integer |
| `DeliveryType` | Enum: `InPerson`, `OnlineLive`, `Recorded` *(type exists now; live/recorded providers are deferred)* |
| `Location` | Physical address or online URL |
| `Notes_Ar`, `Notes_En` | Optional bilingual notes |
| Soft delete | ✅ |

#### API requirements

- Full CRUD for Instructor, Course, Cohort, Session — Admin role only.
- List endpoints support pagination, filtering (by status, category, instructor), and sorting.
- `GET /api/v1/public/courses` — unauthenticated; returns published courses with pricing preview.
- `GET /api/v1/public/courses/{id}/cohorts` — lists available (upcoming/active) cohorts for enrolment discovery.

---

### 3. Pricing, Discounts & Packages

**Goal:** Flexible, auditable pricing with full discount logic computed server-side; never trusted from the client.

#### PricingPlan

| Field | Notes |
|-------|-------|
| `CourseId` | FK; a course may have multiple plans |
| `Name` | e.g. "Full Payment", "Monthly – 3 Instalments" |
| `Type` | Enum: `Full`, `Monthly` |
| `BasePrice` | `decimal(18,2)` in EGP |
| `InstallmentCount` | Null for `Full`; integer ≥ 2 for `Monthly` |
| `InstallmentAmounts[]` | Array of amounts (may be unequal, e.g. larger first payment) |
| `IsActive` | Soft-disable a plan without deletion |

#### Installment schedule generation

- On enrollment with a `Monthly` plan, the system generates `InstallmentCount` installment records with calculated due dates.
- Due date logic: configurable per plan (e.g. every 30 days from enrollment date, or fixed day-of-month).
- Schedule is immutable after generation; any modifications require an admin override action with audit trail.

#### Package

| Field | Notes |
|-------|-------|
| `Name_Ar`, `Name_En` | |
| `CourseIds[]` | Must reference ≥ 2 courses |
| `PackagePrice` | Overrides sum of individual course prices |
| `IsActive` | |
| Soft delete | ✅ |

#### Discount

| Field | Notes |
|-------|-------|
| `Name` | Internal label |
| `DiscountType` | Enum: `Percentage`, `FixedAmount` |
| `Value` | Percentage (0–100) or EGP amount |
| `CouponCode` | Nullable; unique when set |
| `UsageLimit` | Nullable; max redemptions total |
| `PerStudentLimit` | Nullable; max redemptions per student |
| `ValidFrom`, `ValidUntil` | Nullable date bounds |
| `AppliesTo` | Enum: `AllCourses`, `SpecificCourses`, `Packages` |
| `CourseIds[]` / `PackageIds[]` | When `AppliesTo` is specific |
| `IsStackable` | Bool; controls whether it stacks with other discounts |
| Soft delete | ✅ |

#### Pricing calculation service

- A pure, side-effect-free `PricingCalculationService` takes `(courseId/packageId, planId, couponCodes[])` and returns `FinalPrice`, `DiscountBreakdown[]`, and `InstallmentSchedulePreview[]`.
- Stacking policy: configurable globally — default is **one stackable discount at a time**; non-stackable discounts cannot combine with any other.
- Price is **snapshotted** into `Enrollment.AgreedPrice` at enrollment time; no retroactive changes.

#### API requirements

- Admin: full CRUD on PricingPlans, Packages, Discounts.
- `POST /api/v1/pricing/calculate` — authenticated; returns price breakdown before enrollment.
- Coupon validation included in pricing calculation; returns error details if coupon is invalid/expired/exhausted.

---

### 4. Enrollment & Payments

**Goal:** Track the full lifecycle of a student's enrollment from registration through completion, with a cash-only payment flow in v1 and an interface-based gateway for future online payments.

#### Enrollment lifecycle

```
Pending → Active → Completed
              ↓
          Suspended → Active (re-activated)
              ↓
          Cancelled
```

| Status | Trigger |
|--------|---------|
| `Pending` | Created; awaiting first payment confirmation |
| `Active` | First payment recorded (or full payment for `Full` plan) |
| `Suspended` | Overdue installment beyond grace period |
| `Cancelled` | Admin action or student request with refund |
| `Completed` | All installments paid AND cohort end date reached |

#### Payment record

| Field | Notes |
|-------|-------|
| `EnrollmentId` | FK |
| `InstallmentId` | Nullable FK (null = lump-sum or out-of-schedule payment) |
| `AmountPaid` | `decimal(18,2)` EGP |
| `PaidAt` | DateTime |
| `PaymentMethod` | Enum: `Cash` *(v1 only)* |
| `ReceivedByAdminId` | FK to Admin user who recorded it |
| `Notes` | Optional notes |
| `TransactionReference` | Future: gateway transaction ID |

#### Refund record

| Field | Notes |
|-------|-------|
| `EnrollmentId` | FK |
| `Amount` | `decimal(18,2)` EGP |
| `Reason` | Free-text |
| `RefundedAt` | DateTime |
| `ProcessedByAdminId` | FK |

#### Overdue detection

- A background job (Hangfire or `IHostedService`) runs daily.
- Any installment with `DueDate < today` and `Status = Pending` is marked `Overdue`.
- Enrollment moves to `Suspended` when an installment is overdue by more than the configured grace period (`SiteSetting: grace_days_before_suspension`, default 7).

#### Grace-day access policy

- A student with an overdue installment retains **read access** to materials and their schedule during the grace period.
- After suspension: read access is blocked; the student sees a payment-required notice.
- Admin can manually override suspension per enrollment.

#### IPaymentGateway interface (future-proof)

```csharp
public interface IPaymentGateway
{
    Task<PaymentInitiationResult> InitiatePaymentAsync(PaymentRequest request);
    Task<PaymentVerificationResult> VerifyPaymentAsync(string transactionReference);
    Task<RefundResult> RefundAsync(string transactionReference, decimal amount);
}
```

- `CashPaymentGateway` is the only implementation in v1.
- Paymob implementation added later by implementing the same interface.

#### API requirements

- Admin: create enrollment, record cash payment, issue refund, change enrollment status.
- `GET /api/v1/admin/enrollments` — paginated list with filters (status, cohort, overdue flag).
- `GET /api/v1/student/enrollments` — student's own enrollments.
- `GET /api/v1/student/enrollments/{id}/installments` — schedule with balances.

---

### 5. Accounts & Access Control

**Goal:** Secure, flexible identity and authorisation system that supports the platform's three roles today and extensibility for more tomorrow.

#### Identity

- **ASP.NET Core Identity** with `ApplicationUser : IdentityUser`.
- Additional profile fields on `ApplicationUser`:

| Field | Notes |
|-------|-------|
| `FullName_Ar`, `FullName_En` | |
| `PhoneNumber` | Overrides Identity's field for E.164 format |
| `AvatarUrl` | |
| `DateOfBirth` | |
| `NationalId` | Nullable; Egyptian national ID |
| `Gender` | Enum |
| `GuardianName`, `GuardianPhone`, `GuardianEmail`, `GuardianRelationship` | Student-facing fields; null for non-students |
| `IsActivated` | Admin activates account after creation |
| `LastLoginAt` | |

#### JWT + Refresh tokens

| Setting | Value |
|---------|-------|
| Access token lifetime | 15 minutes (configurable) |
| Refresh token lifetime | 7 days (configurable) |
| Refresh token storage | DB table; hashed |
| Rotation | New refresh token issued on every `/auth/refresh` call; old one revoked |
| Revocation | Refresh token can be individually revoked (logout) or bulk-revoked (change password, admin force-logout) |

#### Dynamic RBAC

- Roles and permissions stored in DB (`Roles`, `Permissions`, `RolePermissions` tables).
- Custom `IAuthorizationHandler` loads and caches the permission set for the authenticated user.
- Admin UI (future) or seeded migrations manage role-permission assignments.
- Permission strings follow `resource.action` convention (e.g. `evaluations.create`, `courses.view-any`).

#### Account management rules

| Rule | Detail |
|------|--------|
| Super-admin lockout prevention | The last user in the Admin role cannot be deactivated, deleted, or stripped of the Admin role |
| Admin-created student accounts | Admin can create a student account; system sends an activation email |
| Password reset | Email-based reset link; token expires in 1 hour |
| Account activation | Account is inactive until the admin activates it OR the student activates via email link |
| Lockout | 5 failed login attempts → 15-minute lockout (ASP.NET Identity lockout; configurable) |
| Email uniqueness | Enforced at DB level and Identity layer |

#### API requirements

- `POST /api/v1/auth/login` — returns access token + refresh token.
- `POST /api/v1/auth/refresh` — exchange refresh token.
- `POST /api/v1/auth/logout` — revoke refresh token.
- `POST /api/v1/auth/forgot-password`, `POST /api/v1/auth/reset-password`.
- `POST /api/v1/admin/users` — admin creates student/instructor account.
- `PUT /api/v1/admin/users/{id}/activate`, `/deactivate`, `/force-logout`.
- `GET /api/v1/me` — returns authenticated user's profile.
- Rate limiting on all `/auth/*` endpoints (see §12).

---

### 6. Student Portal

**Goal:** A logged-in student can see everything relevant to their academic journey in one place.

| Endpoint | Description |
|----------|-------------|
| `GET /api/v1/student/enrollments` | All enrollments with status, cohort dates, instructor |
| `GET /api/v1/student/enrollments/{id}` | Detail including installment schedule and balance |
| `GET /api/v1/student/schedule` | Upcoming sessions across all active enrollments; filterable by date range |
| `GET /api/v1/student/installments` | All pending/overdue installments across all enrollments |
| `GET /api/v1/student/materials` | Materials accessible for enrolled courses/cohorts/sessions |
| `GET /api/v1/student/assignments` | Assignments due, submitted, and graded |
| `GET /api/v1/student/assignments/{id}/submission` | Own submission and feedback |
| `GET /api/v1/student/evaluations` | Own evaluations (only those marked visible) |
| `GET /api/v1/student/announcements` | Announcements relevant to enrolled cohorts/courses + global |
| `GET /api/v1/student/attendance` | Own attendance records; summary percentages per cohort |

---

### 7. Evaluation System

**Goal:** Instructors can score students on rubric criteria per session; results feed into a progress-over-time view.

#### Rubric & Criterion

- Each Course has **at most one active Rubric** (replacing the previous one creates a version or requires migration).
- A Rubric contains one or more **Criteria**, each with:
  - `Name_Ar`, `Name_En`
  - `Description_Ar`, `Description_En`
  - `MaxScore` (integer or decimal)
  - `DisplayOrder`

#### Evaluation

| Field | Notes |
|-------|-------|
| `EnrollmentId` | FK (student + cohort) |
| `SessionId` | FK |
| `EvaluatedByInstructorId` | FK |
| `EvaluatedAt` | DateTime |
| `IsVisibleToStudent` | Bool; instructor toggles when ready |
| `Strengths_Ar`, `Strengths_En` | Free-text narrative |
| `Weaknesses_Ar`, `Weaknesses_En` | Free-text narrative |
| `Notes_Ar`, `Notes_En` | General notes |
| `Recommendations_Ar`, `Recommendations_En` | Suggested next steps |

#### EvaluationScore

| Field | Notes |
|-------|-------|
| `EvaluationId` | FK |
| `CriterionId` | FK |
| `Score` | Must be ≤ Criterion.MaxScore |
| `Comment` | Optional per-criterion comment |

#### Progress endpoints

- `GET /api/v1/instructor/cohorts/{cohortId}/students/{studentId}/evaluations` — all sessions for that student.
- `GET /api/v1/instructor/cohorts/{cohortId}/progress` — aggregate: average scores per criterion per student, trend over sessions.
- `GET /api/v1/student/evaluations/progress` — student's own trend (visible evaluations only).

---

### 8. Attendance

**Goal:** Record and query attendance per session per student.

#### Attendance record

| Field | Notes |
|-------|-------|
| `SessionId` | FK |
| `StudentId` | FK (student user ID) |
| `Status` | Enum: `Present`, `Absent`, `Late`, `Excused` |
| `Note` | Optional (e.g. reason for excused absence) |
| `RecordedByInstructorId` | FK |
| `RecordedAt` | DateTime |

#### API requirements

- `POST /api/v1/instructor/sessions/{sessionId}/attendance` — bulk upsert (array of `{studentId, status, note}`).
- `GET /api/v1/instructor/sessions/{sessionId}/attendance` — roster with current statuses.
- `GET /api/v1/instructor/cohorts/{cohortId}/attendance/summary` — per-student totals and percentages.
- `GET /api/v1/student/attendance` — own records with per-cohort summary.
- `GET /api/v1/admin/attendance/summary` — cross-cohort attendance rates (dashboard metric feed).

---

### 9. Materials & Assignments

**Goal:** Instructors attach learning content and tasks; students download/view and submit; instructors grade submissions.

#### Material

| Field | Notes |
|-------|-------|
| `Title_Ar`, `Title_En` | |
| `Description_Ar`, `Description_En` | |
| `MaterialType` | Enum: `File`, `Link` |
| `FileStorageKey` | For files: key in `IFileStorage` (path/blob name) |
| `ExternalUrl` | For links: the URL |
| `ContentType` | MIME type (populated on upload) |
| `FileSizeBytes` | |
| `Scope` | Enum: `Course`, `Cohort`, `Session` |
| `ScopeId` | FK to the scoped entity |
| `UploadedByUserId` | |
| `IsPublished` | Instructor can prepare and publish later |
| Soft delete | ✅ |

#### File storage abstraction

```csharp
public interface IFileStorage
{
    Task<string> UploadAsync(Stream content, string fileName, string contentType);
    Task<Stream> DownloadAsync(string storageKey);
    Task DeleteAsync(string storageKey);
    Task<Uri> GetTemporaryUrlAsync(string storageKey, TimeSpan expiry);
}
```

- `LocalDiskFileStorage` for development/testing.
- Files are **never served directly** via a static route; download is always through an authorized API endpoint that checks enrollment or role.

#### Assignment

| Field | Notes |
|-------|-------|
| `Title_Ar`, `Title_En` | |
| `Description_Ar`, `Description_En` | |
| `Scope` | Enum: `Course`, `Cohort` |
| `ScopeId` | FK |
| `DueDate` | DateTime |
| `LatePolicy` | Enum: `NotAccepted`, `Accepted`, `AcceptedWithPenalty` |
| `PenaltyPercentage` | Nullable; applicable when `AcceptedWithPenalty` |
| `MaxScore` | |
| `IsPublished` | |
| Soft delete | ✅ |

#### Submission

| Field | Notes |
|-------|-------|
| `AssignmentId` | FK |
| `StudentId` | FK |
| `SubmittedAt` | DateTime |
| `IsLate` | Bool; computed at submission time |
| `TextContent` | Nullable; typed response |
| `FileStorageKey` | Nullable; uploaded file |
| `Grade` | Nullable; filled when graded |
| `GradedScore` | Nullable decimal |
| `GradedAt` | DateTime |
| `GradedByUserId` | FK |
| `Feedback_Ar`, `Feedback_En` | Bilingual feedback |

#### API requirements

- Instructor: upload material (chunked multipart), create assignment, grade submission.
- Student: list accessible materials, download material (authorized), submit assignment, view own grade/feedback.
- Admin: full visibility; can delete materials/assignments.

---

### 10. Announcements & Notifications

**Goal:** Instructors and Admin can broadcast important information; students receive it in-app and by email.

#### Announcement

| Field | Notes |
|-------|-------|
| `Title_Ar`, `Title_En` | |
| `Body_Ar`, `Body_En` | Rich text (HTML or Markdown) |
| `Audience` | Enum: `All`, `Course`, `Cohort` |
| `AudienceId` | FK when not `All` |
| `PublishAt` | Nullable; schedule for future publish |
| `ExpiresAt` | Nullable |
| `CreatedByUserId` | |
| `IsPublished` | |

#### Notification triggers

| Event | Audience | Channel |
|-------|----------|---------|
| New announcement published | Scoped students | In-app + Email |
| New material uploaded | Enrolled students in scope | In-app |
| New assignment created | Enrolled students in scope | In-app + Email |
| Assignment graded | Submitting student | In-app + Email |
| Installment due in N days (configurable) | Student | In-app + Email |
| Installment overdue | Student + Admin | In-app + Email |
| Enrollment activated | Student | Email |
| Account created by admin | New user | Email (with activation link) |
| Password reset requested | Requesting user | Email |
| New evaluation visible | Student | In-app |

#### INotificationSender interface

```csharp
public interface INotificationSender
{
    Task SendAsync(NotificationMessage message, CancellationToken ct = default);
}
```

- `EmailNotificationSender` (SMTP via MailKit) is the v1 implementation.
- WhatsApp sender plugs in later.
- In-app notifications stored in a `Notifications` table; read/unread tracking.

---

### 11. Admin Dashboard Metrics

**Goal:** Admin sees a real-time overview of platform health and financials without running manual queries.

| Metric | Description |
|--------|-------------|
| **Active students** | Count of users with at least one `Active` enrollment |
| **Total enrollments** | Count by status (Active, Pending, Suspended, Completed, Cancelled) |
| **Revenue (collected)** | Sum of all `Payment.AmountPaid` in a date range |
| **Revenue (expected)** | Sum of all installment amounts with `DueDate` in range |
| **Overdue balances** | Sum of overdue installment amounts; count of affected students |
| **Attendance rate** | Overall Present+Late / (Present+Late+Absent) across all sessions in a period |
| **Cohort fill rate** | Current enrollment count / `MaxCapacity` per cohort (where capacity set) |
| **Top courses by enrollment** | Ranked list of courses by enrollment count |
| **Payment method breakdown** | By `PaymentMethod` enum value (v1: 100% Cash) |

- `GET /api/v1/admin/dashboard` — returns all metrics in one call; optional `?from=&to=` date filters.
- Each metric also has a dedicated endpoint for drill-down.
- Metrics are computed on-demand in v1 (no separate OLAP store); query optimised with appropriate indexes.

---

### 12. Infrastructure & Cross-Cutting Concerns

| Concern | Implementation |
|---------|---------------|
| **API documentation** | Swashbuckle / OpenAPI 3.0; Swagger UI at `/swagger`; ReDoc at `/api-docs`; auth schemes documented |
| **Health checks** | `/healthz/live` (liveness) and `/healthz/ready` (readiness — checks DB connectivity, file storage); ASP.NET Core Health Checks |
| **Structured logging** | Serilog; sinks: Console (JSON in prod), File (rolling daily), optionally Seq; correlation ID on every request |
| **Rate limiting** | `Microsoft.AspNetCore.RateLimiting`; fixed-window on `/api/v1/auth/*` (e.g. 10 req/min per IP); configurable per endpoint group |
| **CORS** | Configurable allowed origins via `appsettings.json`; no wildcard in production |
| **API versioning** | `Asp.Versioning`; route-based `/api/v1/…`; deprecation header support |
| **Soft delete** | All core entities: `IsDeleted bool`, `DeletedAt DateTime?`; global EF Core query filter excludes deleted records; Admin endpoints can include deleted with `?includeDeleted=true` |
| **Audit log** | `AuditLog` table: `UserId`, `Action`, `EntityType`, `EntityId`, `OldValues` (JSON), `NewValues` (JSON), `Timestamp`, `IpAddress`; written by application service layer, not DB triggers |
| **Background jobs** | `IHostedService` or Hangfire for: overdue detection, scheduled notifications, future recording processing |
| **Error handling** | Global exception handler middleware; `ProblemDetails` (RFC 7807) responses; no stack traces in production |
| **Validation** | FluentValidation on all command/request DTOs; errors returned as `ProblemDetails` with field-level details |
| **Docker** | `Dockerfile` (multi-stage: build + runtime); `docker-compose.yml` (API + PostgreSQL + optional Seq); `.env.example` provided |
| **Configuration** | 12-factor: all secrets via environment variables or `appsettings.{Environment}.json`; no secrets in source control |
| **Database migrations** | EF Core Migrations; applied at startup in non-production or via `dotnet ef database update` in CI |

---

## Later — Designed-for, Not Built in v1

The following features are architecturally accounted for (interfaces defined, schema columns/tables stubbed where needed) but are **explicitly out of scope** for v1 delivery.

| Feature | Architecture hook | Effort estimate |
|---------|------------------|-----------------|
| **Live online sessions (Google Meet)** | `ILiveSessionProvider` interface; `Session.MeetingUrl` column | Medium |
| **Lecture recording upload & streaming** | `Recording` entity; `IFileStorage` handles large blobs; streaming endpoint pattern defined | Large |
| **Paymob online payment gateway** | `IPaymentGateway` interface; `Payment.TransactionReference` column | Medium |
| **WhatsApp notifications** | `INotificationSender` interface; WhatsApp sender adds as second implementation | Small |
| **Certificates with QR verification** | `Certificate` entity designed; QR code = signed JWT; not generated yet | Medium |
| **Public student skill profile** | Extension fields on `ApplicationUser`; visibility flag | Small |
| **Mobile app / PWA** | API-first design; token auth already supports mobile | Large (separate project) |
| **Multi-sibling accounts linked to guardian** | Guardian fields on student today; full `Guardian` entity + linking in future | Medium |

> [!IMPORTANT]  
> When implementing v1, do **not** hard-code assumptions that prevent these features. For example: always resolve sessions through `ILiveSessionProvider`, always send files through `IFileStorage`, always dispatch notifications through `INotificationSender`.

---

## Non-Functional Requirements

### Security

| Requirement | Measurable criterion |
|-------------|---------------------|
| Authentication | All non-public endpoints require a valid JWT; invalid/expired tokens return `401` |
| Authorisation | All state-changing operations check the caller's permissions from DB; `403` on insufficient rights |
| Token security | Access tokens ≤ 15 min lifetime; refresh tokens stored hashed; rotation on every refresh |
| Super-admin protection | System refuses any operation that would remove the last Admin; unit-tested |
| Input validation | All inputs validated with FluentValidation; no raw SQL string concatenation; EF Core parameterised queries only |
| File upload safety | MIME type verified server-side (not trusted from header alone); max file size enforced (configurable, default 50 MB); file extension allowlist |
| Sensitive data | Passwords hashed (ASP.NET Identity default: PBKDF2 SHA-256); no PII in logs; no secrets in source |
| Rate limiting | `/auth/*` endpoints: ≤ 10 requests / minute / IP; `429 Too Many Requests` with `Retry-After` header |
| HTTPS | Enforced in production via HSTS header; HTTP redirected |
| CORS | Allowlist of origins in config; wildcard `*` prohibited in production |

### Performance

| Requirement | Measurable criterion |
|-------------|---------------------|
| API response time | p95 latency ≤ 300 ms for list endpoints under typical load (≤ 50 concurrent users); p99 ≤ 1 s |
| Dashboard metrics | `/admin/dashboard` responds in ≤ 1 s with proper indexing; monitored |
| Database queries | No N+1 queries; EF Core queries reviewed with `LogTo` during development; slow query log threshold 500 ms |
| Pagination | All list endpoints are paginated; default page size 20, max 100 |
| File downloads | Authorized file serving uses streaming (no full file buffered in memory); supports `Range` header for partial content |
| Background jobs | Overdue detection job completes in ≤ 5 minutes for up to 10 000 installments |

### Reliability & Availability

| Requirement | Criterion |
|-------------|----------|
| Health checks | `/healthz/ready` must return `200` before traffic is routed (used by Docker/k8s probes) |
| Graceful shutdown | `IHostedService` and Hangfire jobs handle `CancellationToken`; no abrupt mid-write shutdowns |
| Database resilience | EF Core retry policy for transient failures (3 retries, exponential back-off) |
| Error handling | Unhandled exceptions are caught, logged with correlation ID, and return `500 ProblemDetails`; no raw exceptions exposed |

### Testability

| Requirement | Criterion |
|-------------|----------|
| Unit tests | All domain services and calculation logic covered; target ≥ 80% line coverage on Application layer |
| Integration tests | Key API flows covered end-to-end using `WebApplicationFactory` + `Testcontainers` (PostgreSQL); all payment, enrollment, and auth flows must have integration tests |
| Test isolation | No shared mutable state between tests; each integration test uses a clean database transaction or dedicated schema |
| Interfaces | `IPaymentGateway`, `IFileStorage`, `INotificationSender`, `ILiveSessionProvider` are mockable; no `new ConcreteImpl()` in application code |
| CI gate | All tests must pass in CI before merge to main |

### Maintainability

| Requirement | Criterion |
|-------------|----------|
| Architecture | Clean Architecture layers enforced; no Infrastructure references in Domain or Application projects (verified by ArchUnit-style analyzer tests) |
| Code style | `.editorconfig` + StyleCop or Roslyn analyzers; warnings treated as errors in CI |
| API versioning | Any breaking change to an existing endpoint introduces a new version; old version deprecated (not deleted) for ≥ one release cycle |
| Documentation | All public API endpoints documented in OpenAPI; XML doc comments on all public types in Domain and Application layers |
| Observability | Every request has a correlation ID in logs; structured log fields enable filtering by `userId`, `enrollmentId`, `cohortId`; log level configurable per environment |
| Bilingual consistency | A linting step (or code review checklist) ensures no new user-facing string is added without both `_Ar` and `_En` variants |
| Dependency management | `Directory.Packages.props` (Central Package Management) for NuGet; no floating version ranges |

---

*Previous: [00-overview.md](./00-overview.md)*

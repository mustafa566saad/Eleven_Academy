# 03 – Domain Model

> **Phase A Documentation** | Eleven Academy Platform Backend

---

## Overview

This document defines the complete domain model for the Eleven Academy platform, including all entities, their fields, relationships, and business invariants.

---

## Entity Reference

### Identity & Access

#### `User` *(extends ASP.NET Core Identity `ApplicationUser`)*
| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK |
| Email | string | Required. Unique index on non-null NormalizedEmail, including pending accounts. |
| EmailConfirmed | bool | Required for login, bearer access and refresh. |
| PasswordHash | string | Identity-managed |
| FirstName | string | |
| LastName | string | |
| PhoneNumber | string? | |
| Address | string? | Required for student registration (1–300 characters). Nullable for existing users. |
| IsActive | bool | Default: true |
| IsDeleted | bool | Soft-delete flag |
| DeletedAt | DateTime? | UTC |
| ProfilePictureStorageKey | string? | Blob/object storage reference |
| TimeZone | string | Default: `"Africa/Cairo"` |
| PreferredLanguage | string | `ar` or `en` |
| CreatedAt | DateTime | UTC |
| UpdatedAt | DateTime | UTC |

#### `Role` *(extends `IdentityRole`)*
| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK |
| Name | string | Unique |
| Description | string | |
| IsSystem | bool | System roles cannot be deleted |

#### `Permission`
| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK |
| Code | string | Unique, e.g. `courses.publish` |
| Description | string | |
| Module | string | Grouping label, e.g. `Courses` |

#### `RolePermission` *(join)*
| Field | Type | Notes |
|---|---|---|
| RoleId | Guid | FK → Role |
| PermissionId | Guid | FK → Permission |

#### `UserRole` *(IdentityUserRole)*
| Field | Type | Notes |
|---|---|---|
| UserId | Guid | FK → User |
| RoleId | Guid | FK → Role |

#### `Instructor`
| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK |
| UserId | Guid? | FK → User (optional login link) |
| PhotoKey | string? | Storage key under `public/instructors` |
| DisplayOrder | int | Ascending display order |
| IsActive | bool | Visible in catalog |
| CreatedAt | DateTimeOffset | UTC |
| CreatedBy | string? | |
| UpdatedAt | DateTimeOffset? | UTC |
| UpdatedBy | string? | |
| IsDeleted | bool | Soft-delete flag |
| DeletedAt | DateTimeOffset? | UTC |

#### `InstructorTranslation`
| Field | Type | Notes |
|---|---|---|
| InstructorId | Guid | FK → Instructor |
| LanguageCode | string | `ar` or `en` |
| Name | string | |
| Bio | string | |
| Specialization | string | |

---

### Public Content / Site Settings

#### `SiteSetting`
| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK |
| Key | string | Unique |
| ValueType | enum | `Text / Json / Number / Bool` |
| Value | string | Stored as string regardless of type |
| IsPublic | bool | Exposed to unauthenticated clients? |
| Description | string | |
| UpdatedAt | DateTime | UTC |
| UpdatedBy | Guid | FK → User |

#### `SiteSettingTranslation`
| Field | Type | Notes |
|---|---|---|
| SiteSettingId | Guid | FK → SiteSetting |
| LanguageCode | string | `ar` or `en` |
| Value | string | Localized value |

#### `Gallery`
| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK |
| FileKey | string | Storage key under `public/gallery` |
| DisplayOrder | int | Ascending display order |
| CreatedAt | DateTimeOffset | UTC timestamp |

#### `Testimonial`
| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK |
| AuthorName | string | Name of the testimonial author (max 200) |
| PhotoStorageKey | string? | Storage key for the author's photo (e.g. `public/gallery/...`) |
| DisplayOrder | int | Order for display (ascending) |
| IsPublished | bool | Whether the testimonial is publicly visible |
| CreatedAt | DateTimeOffset | Timestamp when the testimonial was created |

#### `TestimonialTranslation`
| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK |
| TestimonialId | Guid | FK → Testimonial (cascade delete) |
| LanguageCode | string | Language code (`ar` or `en`, max 10) |
| Content | string | Testimonial quote/text (max 4000) |
| AuthorTitle | string? | Localized job title or role (max 200) | |

#### `FaqItem`
| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK |
| DisplayOrder | int | Ascending display order |
| IsPublished | bool | Whether the FAQ item is publicly visible |
| CreatedAt | DateTimeOffset | Timestamp when the FAQ item was created |

#### `FaqItemTranslation`
| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK |
| FaqItemId | Guid | FK → FaqItem (cascade delete) |
| LanguageCode | string | Language code (`ar` or `en`, max 10) |
| Question | string | Frequently asked question (max 1000) |
| Answer | string | Answer text (max 4000) |

---

### Courses

#### `Course`
| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK |
| Slug | string | Unique, URL-friendly |
| ThumbnailStorageKey | string? | |
| Level | enum | `Beginner / Intermediate / Advanced` |
| IsPublic | bool | |
| IsDeleted | bool | |
| DeletedAt | DateTime? | UTC |
| DisplayOrder | int | |
| CreatedAt | DateTime | UTC |
| UpdatedAt | DateTime | UTC |
| CreatedBy | Guid | FK → User |
| UpdatedBy | Guid | FK → User |

#### `CourseTranslation`
| Field | Type | Notes |
|---|---|---|
| CourseId | Guid | FK → Course |
| LanguageCode | string | `ar` or `en` |
| Title | string | |
| Description | string | |
| ShortDescription | string | |
| WhatYouLearn | string | JSON array stored as string |

#### `CourseInstructor` *(join, ordered)*
| Field | Type | Notes |
|---|---|---|
| CourseId | Guid | FK → Course |
| InstructorId | Guid | FK → Instructor |
| DisplayOrder | int | |
| IsPrimary | bool | |

#### `Cohort`
| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK |
| CourseId | Guid | FK → Course |
| Code | string | Short human identifier |
| StartDate | DateOnly | |
| EndDate | DateOnly | |
| Capacity | int? | null = unlimited |
| EnrolledCount | int | Maintained via domain events |
| Status | enum | `Draft / Active / Completed / Cancelled` |
| Location | string? | Physical location if applicable |
| Notes | string? | |
| IsDeleted | bool | |
| DeletedAt | DateTime? | UTC |
| CreatedAt | DateTime | UTC |
| UpdatedAt | DateTime | UTC |

#### `Session`
| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK |
| CohortId | Guid | FK → Cohort |
| Title | string | |
| Description | string? | |
| ScheduledAt | DateTime | UTC |
| DurationMinutes | int | |
| Type | enum | `InPerson / Live / Recorded` |
| SequenceNumber | int | Unique within cohort |
| MeetingProvider | enum? | `GoogleMeet / Zoom / Teams` |
| MeetingUrl | string? | |
| ExternalEventId | string? | Calendar/integration reference |
| IsDeleted | bool | |
| DeletedAt | DateTime? | UTC |
| CreatedAt | DateTime | UTC |
| UpdatedAt | DateTime | UTC |

#### `Recording`
| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK |
| SessionId | Guid | FK → Session |
| StorageKey | string? | |
| ExternalUrl | string? | |
| DurationSeconds | int? | |
| Status | enum | `Pending / Processing / Ready / Failed` |
| Visibility | enum | `Public / EnrolledOnly / Hidden` |
| UploadedAt | DateTime | UTC |
| ProcessedAt | DateTime? | UTC |

---

### Pricing

#### `PricingPlan`
| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK |
| CourseId | Guid | FK → Course |
| Name | string | |
| PlanType | enum | `Full / Monthly` |
| FullAmount | decimal? | Required if PlanType = Full |
| DiscountedFullAmount | decimal? | Optional promotional price |
| InstallmentCount | int? | Required if PlanType = Monthly |
| InstallmentAmount | decimal? | Per-installment amount |
| DueDayOfMonth | int? | 1–28 |
| IsActive | bool | |
| ValidFrom | DateTime? | UTC |
| ValidTo | DateTime? | UTC |
| CreatedAt | DateTime | UTC |
| UpdatedAt | DateTime | UTC |

#### `Package`
| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK |
| Slug | string | Unique |
| ThumbnailStorageKey | string? | |
| Price | decimal | |
| IsActive | bool | |

#### `PackageTranslation`
| Field | Type | Notes |
|---|---|---|
| PackageId | Guid | FK → Package |
| LanguageCode | string | `ar` or `en` |
| Title | string | |
| Description | string | |

#### `PackageCourse` *(join)*
| Field | Type | Notes |
|---|---|---|
| PackageId | Guid | FK → Package |
| CourseId | Guid | FK → Course |
| DisplayOrder | int | |

#### `Discount`
| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK |
| Code | string? | Unique coupon code (nullable = auto-applied) |
| Name | string | Internal label |
| Type | enum | `Percentage / FixedAmount` |
| Value | decimal | Amount or percentage |
| Scope | enum | `Course / Plan / Package / All` |
| ScopeEntityId | Guid? | FK to scoped entity |
| MaxUsageCount | int? | null = unlimited |
| UsageCount | int | |
| ValidFrom | DateTime? | UTC |
| ValidTo | DateTime? | UTC |
| IsActive | bool | |
| StackingPolicy | enum | `NotStackable / StackableWithSameType / AlwaysStackable` |
| CreatedAt | DateTime | UTC |
| CreatedBy | Guid | FK → User |

---

### Enrollment & Payments

#### `Enrollment`
| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK |
| UserId | Guid | FK → User (student) |
| CohortId | Guid? | FK → Cohort |
| PackageId | Guid? | FK → Package |
| PricingPlanId | Guid | FK → PricingPlan |
| SnapshotPriceData | string | JSON – full price calculation snapshot at enrollment time |
| Status | enum | `Active / Suspended / Completed / Cancelled / Refunded` |
| EnrolledAt | DateTime | UTC |
| CreatedBy | Guid | FK → User (admin/staff) |
| Notes | string? | |
| IsDeleted | bool | |
| DeletedAt | DateTime? | UTC |

#### `Installment`
| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK |
| EnrollmentId | Guid | FK → Enrollment |
| SequenceNumber | int | |
| Amount | decimal | |
| DueDate | DateOnly | |
| Status | enum | `Pending / Paid / PartiallyPaid / Overdue / Cancelled` |
| PaidAmount | decimal | Default: 0 |
| CreatedAt | DateTime | UTC |
| UpdatedAt | DateTime | UTC |

#### `Payment`
| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK |
| InstallmentId | Guid | FK → Installment |
| Amount | decimal | |
| PaidAt | DateTime | UTC |
| Method | enum | `Cash / BankTransfer / OnlineCard` |
| ReferenceNumber | string? | Receipt or bank ref |
| Notes | string? | |
| RecordedBy | Guid | FK → User |
| IsRefund | bool | |
| RefundReason | string? | |
| Provider | string? | e.g. `Paymob` |
| ExternalTransactionId | string? | |
| ExternalStatus | string? | |
| CreatedAt | DateTime | UTC |

---

### Evaluations

#### `EvaluationRubric`
| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK |
| CourseId | Guid | FK → Course |
| Name | string | |
| Description | string? | |
| IsActive | bool | |
| CreatedAt | DateTime | UTC |
| UpdatedAt | DateTime | UTC |

#### `EvaluationCriterion`
| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK |
| RubricId | Guid | FK → EvaluationRubric |
| Name | string | |
| Description | string | |
| MaxScore | int | |
| DisplayOrder | int | |

#### `EvaluationCriterionTranslation`
| Field | Type | Notes |
|---|---|---|
| CriterionId | Guid | FK → EvaluationCriterion |
| LanguageCode | string | `ar` or `en` |
| Name | string | |
| Description | string | |

#### `Evaluation`
| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK |
| StudentUserId | Guid | FK → User |
| CohortId | Guid | FK → Cohort |
| InstructorUserId | Guid | FK → User |
| SessionId | Guid? | FK → Session (null = period-based) |
| EvaluationDate | DateOnly | |
| Strengths | string | |
| Weaknesses | string | |
| Notes | string? | |
| Recommendations | string? | |
| IsVisible | bool | Visible to student? |
| CreatedAt | DateTime | UTC |
| UpdatedAt | DateTime | UTC |

#### `EvaluationScore`
| Field | Type | Notes |
|---|---|---|
| EvaluationId | Guid | FK → Evaluation |
| CriterionId | Guid | FK → EvaluationCriterion |
| Score | int | Must be ≤ criterion MaxScore |

---

### Attendance

#### `AttendanceRecord`
| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK |
| SessionId | Guid | FK → Session |
| StudentUserId | Guid | FK → User |
| Status | enum | `Present / Absent / Late / Excused` |
| Notes | string? | |
| MarkedAt | DateTime | UTC |
| MarkedBy | Guid | FK → User (instructor/admin) |
| UpdatedAt | DateTime | UTC |

---

### Materials

#### `Material`
| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK |
| Title | string | |
| Description | string? | |
| Type | enum | `File / Link` |
| StorageKey | string? | Required if Type = File |
| FileName | string? | Original file name |
| FileMimeType | string? | |
| FileSizeBytes | long? | |
| ExternalUrl | string? | Required if Type = Link |
| Scope | enum | `Course / Cohort / Session` |
| ScopeEntityId | Guid | FK to Course, Cohort, or Session |
| DisplayOrder | int | |
| IsVisible | bool | |
| UploadedBy | Guid | FK → User |
| CreatedAt | DateTime | UTC |
| IsDeleted | bool | |
| DeletedAt | DateTime? | UTC |

---

### Assignments

#### `Assignment`
| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK |
| CohortId | Guid | FK → Cohort |
| Title | string | |
| Description | string | |
| DueDate | DateTime | UTC |
| MaxScore | decimal? | |
| LateSubmissionPolicy | enum | `NotAllowed / AllowedWithPenalty / Allowed` |
| LatePenaltyPercentage | decimal? | Required if Policy = AllowedWithPenalty |
| IsPublished | bool | |
| CreatedBy | Guid | FK → User |
| CreatedAt | DateTime | UTC |
| UpdatedAt | DateTime | UTC |
| IsDeleted | bool | |
| DeletedAt | DateTime? | UTC |

#### `AssignmentAttachment` *(join)*
| Field | Type | Notes |
|---|---|---|
| AssignmentId | Guid | FK → Assignment |
| MaterialId | Guid | FK → Material |

#### `Submission`
| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK |
| AssignmentId | Guid | FK → Assignment |
| StudentUserId | Guid | FK → User |
| SubmittedAt | DateTime | UTC |
| IsLate | bool | |
| TextContent | string? | |
| Status | enum | `Draft / Submitted / Graded / Returned` |
| Score | decimal? | |
| Feedback | string? | |
| GradedAt | DateTime? | UTC |
| GradedBy | Guid? | FK → User |
| CreatedAt | DateTime | UTC |
| UpdatedAt | DateTime | UTC |

#### `SubmissionAttachment`
| Field | Type | Notes |
|---|---|---|
| SubmissionId | Guid | FK → Submission |
| StorageKey | string | |
| FileName | string | |
| FileMimeType | string | |
| FileSizeBytes | long | |
| UploadedAt | DateTime | UTC |

---

### Announcements & Notifications

#### `Announcement`
| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK |
| Title | string | |
| Content | string | |
| Scope | enum | `All / Course / Cohort` |
| ScopeEntityId | Guid? | FK to scoped entity |
| IsPublished | bool | |
| PublishedAt | DateTime? | UTC |
| CreatedBy | Guid | FK → User |
| CreatedAt | DateTime | UTC |
| IsDeleted | bool | |
| DeletedAt | DateTime? | UTC |

#### `Notification`
| Field | Type | Notes |
|---|---|---|
| Id | Guid | PK |
| UserId | Guid | FK → User |
| Title | string | |
| Body | string | |
| Type | string | e.g. `NewAssignment`, `PaymentDue` |
| ReferenceId | Guid? | |
| ReferenceType | string? | e.g. `Assignment`, `Installment` |
| IsRead | bool | |
| ReadAt | DateTime? | UTC |
| CreatedAt | DateTime | UTC |

#### `AuditLog`
| Field | Type | Notes |
|---|---|---|
| Id | long | Identity, PK |
| EntityName | string | e.g. `Enrollment` |
| EntityId | string | String form of PK |
| Action | enum | `Created / Updated / Deleted` |
| OldValues | string? | JSON snapshot |
| NewValues | string? | JSON snapshot |
| ChangedBy | Guid? | FK → User |
| ChangedAt | DateTime | UTC |
| IpAddress | string? | |

---

## Business Invariants

### Enrollment
- A student can only enroll in a cohort that has `Status = Active`.
- Enrollment is rejected if `Cohort.Capacity` is set and `EnrolledCount >= Capacity`.
- Price **must** be snapshotted into `SnapshotPriceData` (JSON) at the moment of enrollment — no live price recalculation after the fact.
- A user may have **at most one active** `Enrollment` per cohort (unique constraint on `UserId + CohortId` where `Status = Active`).

### Installment
- The sum of all `Installment.Amount` values for an enrollment must equal the agreed total from `SnapshotPriceData`.
- `DueDate` values across installments must be strictly ascending in `SequenceNumber` order.

### Payment
- `Payment.Amount` cannot cause `Installment.PaidAmount` to exceed `Installment.Amount`.

### Evaluation
- An instructor may only evaluate students who are enrolled in cohorts where that instructor is assigned (via `CourseInstructor`).

### Submission
- If `Assignment.LateSubmissionPolicy = NotAllowed`, a submission attempted after `Assignment.DueDate` must be rejected.

### Session
- `Session.SequenceNumber` must be unique within its `CohortId`.

### Discount
- `Discount.UsageCount` cannot exceed `Discount.MaxUsageCount` (when not null).
- `ValidFrom` and `ValidTo` are enforced at application time; expired discounts must not be applied.

### Role
- Roles with `IsSystem = true` (e.g., `Admin`, `Instructor`, `Student`) cannot be deleted.

---

## Entity Relationship Diagram

```mermaid
erDiagram

    %% ── Identity & Access ───────────────────────────────
    User {
        Guid Id PK
        string Email
        string FirstName
        string LastName
        bool IsActive
        bool IsDeleted
        string TimeZone
        string PreferredLanguage
        DateTime CreatedAt
    }
    Role {
        Guid Id PK
        string Name
        bool IsSystem
    }
    Permission {
        Guid Id PK
        string Code
        string Module
    }
    RolePermission {
        Guid RoleId FK
        Guid PermissionId FK
    }
    Instructor {
        Guid Id PK
        Guid UserId FK
        bool IsPublic
        int DisplayOrder
    }
    InstructorTranslation {
        Guid InstructorId FK
        string LanguageCode
        string Name
        string Bio
    }

    %% ── Public Content ──────────────────────────────────
    SiteSetting {
        Guid Id PK
        string Key
        string ValueType
        bool IsPublic
    }
    SiteSettingTranslation {
        Guid SiteSettingId FK
        string LanguageCode
        string Value
    }

    %% ── Courses ─────────────────────────────────────────
    Course {
        Guid Id PK
        string Slug
        string Level
        bool IsPublic
        int DisplayOrder
    }
    CourseTranslation {
        Guid CourseId FK
        string LanguageCode
        string Title
        string Description
    }
    CourseInstructor {
        Guid CourseId FK
        Guid InstructorId FK
        bool IsPrimary
        int DisplayOrder
    }
    Cohort {
        Guid Id PK
        Guid CourseId FK
        string Code
        DateOnly StartDate
        DateOnly EndDate
        int EnrolledCount
        string Status
    }
    Session {
        Guid Id PK
        Guid CohortId FK
        string Title
        DateTime ScheduledAt
        int DurationMinutes
        string Type
        int SequenceNumber
        string MeetingUrl
    }
    Recording {
        Guid Id PK
        Guid SessionId FK
        string StorageKey
        string Status
        string Visibility
    }

    %% ── Pricing ─────────────────────────────────────────
    PricingPlan {
        Guid Id PK
        Guid CourseId FK
        string PlanType
        decimal FullAmount
        int InstallmentCount
        decimal InstallmentAmount
        bool IsActive
    }
    Package {
        Guid Id PK
        string Slug
        decimal Price
        bool IsActive
    }
    PackageCourse {
        Guid PackageId FK
        Guid CourseId FK
        int DisplayOrder
    }
    Discount {
        Guid Id PK
        string Code
        string Type
        decimal Value
        string Scope
        int MaxUsageCount
        int UsageCount
        bool IsActive
    }

    %% ── Enrollment & Payments ───────────────────────────
    Enrollment {
        Guid Id PK
        Guid UserId FK
        Guid CohortId FK
        Guid PackageId FK
        Guid PricingPlanId FK
        string SnapshotPriceData
        string Status
        DateTime EnrolledAt
    }
    Installment {
        Guid Id PK
        Guid EnrollmentId FK
        int SequenceNumber
        decimal Amount
        DateOnly DueDate
        string Status
        decimal PaidAmount
    }
    Payment {
        Guid Id PK
        Guid InstallmentId FK
        decimal Amount
        DateTime PaidAt
        string Method
        bool IsRefund
        string Provider
    }

    %% ── Evaluations ─────────────────────────────────────
    EvaluationRubric {
        Guid Id PK
        Guid CourseId FK
        string Name
        bool IsActive
    }
    EvaluationCriterion {
        Guid Id PK
        Guid RubricId FK
        string Name
        int MaxScore
        int DisplayOrder
    }
    Evaluation {
        Guid Id PK
        Guid StudentUserId FK
        Guid CohortId FK
        Guid InstructorUserId FK
        Guid SessionId FK
        DateOnly EvaluationDate
        string Strengths
        string Weaknesses
        bool IsVisible
    }
    EvaluationScore {
        Guid EvaluationId FK
        Guid CriterionId FK
        int Score
    }

    %% ── Attendance ──────────────────────────────────────
    AttendanceRecord {
        Guid Id PK
        Guid SessionId FK
        Guid StudentUserId FK
        string Status
        DateTime MarkedAt
        Guid MarkedBy FK
    }

    %% ── Materials ───────────────────────────────────────
    Material {
        Guid Id PK
        string Title
        string Type
        string Scope
        Guid ScopeEntityId
        bool IsVisible
        int DisplayOrder
    }

    %% ── Assignments ─────────────────────────────────────
    Assignment {
        Guid Id PK
        Guid CohortId FK
        string Title
        DateTime DueDate
        string LateSubmissionPolicy
        bool IsPublished
    }
    Submission {
        Guid Id PK
        Guid AssignmentId FK
        Guid StudentUserId FK
        DateTime SubmittedAt
        bool IsLate
        string Status
        decimal Score
    }
    SubmissionAttachment {
        Guid SubmissionId FK
        string StorageKey
        string FileName
    }

    %% ── Announcements & Notifications ───────────────────
    Announcement {
        Guid Id PK
        string Title
        string Scope
        Guid ScopeEntityId
        bool IsPublished
        Guid CreatedBy FK
    }
    Notification {
        Guid Id PK
        Guid UserId FK
        string Title
        string Type
        bool IsRead
    }
    AuditLog {
        long Id PK
        string EntityName
        string EntityId
        string Action
        Guid ChangedBy FK
        DateTime ChangedAt
    }

    %% ── Relationships ───────────────────────────────────

    %% Identity
    Role ||--o{ RolePermission : "grants"
    RolePermission }o--|| Permission : "references"
    User ||--o{ Instructor : "has profile"
    Instructor ||--o{ InstructorTranslation : "translated by"

    %% Site Settings
    SiteSetting ||--o{ SiteSettingTranslation : "translated by"

    %% Courses
    Course ||--o{ CourseTranslation : "translated by"
    Course ||--o{ CourseInstructor : "taught by"
    CourseInstructor }o--|| Instructor : "references"
    Course ||--o{ Cohort : "runs as"
    Course ||--o{ PricingPlan : "priced via"
    Course ||--o{ EvaluationRubric : "assessed by"

    %% Cohort / Session
    Cohort ||--o{ Session : "contains"
    Session ||--o{ Recording : "recorded as"
    Session ||--o{ AttendanceRecord : "tracked via"
    AttendanceRecord }o--|| User : "for student"

    %% Pricing & Packages
    Package ||--o{ PackageCourse : "includes"
    PackageCourse }o--|| Course : "references"

    %% Enrollment
    User ||--o{ Enrollment : "enrolls"
    Enrollment }o--|| Cohort : "for cohort"
    Enrollment }o--|| PricingPlan : "under plan"
    Enrollment }o--o| Package : "via package"
    Enrollment ||--o{ Installment : "split into"
    Installment ||--o{ Payment : "paid via"

    %% Evaluations
    EvaluationRubric ||--o{ EvaluationCriterion : "contains"
    Evaluation }o--|| User : "evaluates student"
    Evaluation }o--|| Cohort : "within cohort"
    Evaluation }o--o| Session : "for session"
    Evaluation ||--o{ EvaluationScore : "scored by"
    EvaluationScore }o--|| EvaluationCriterion : "against criterion"

    %% Assignments
    Assignment }o--|| Cohort : "belongs to"
    Assignment ||--o{ Submission : "receives"
    Submission }o--|| User : "submitted by"
    Submission ||--o{ SubmissionAttachment : "has files"

    %% Notifications
    Notification }o--|| User : "sent to"
```

---

## Relationship Summary

| From | Cardinality | To | Note |
|---|---|---|---|
| User | 1..* | Enrollment | A student can have multiple enrollments (different cohorts) |
| Enrollment | *..1 | Cohort | Each enrollment targets one cohort |
| Enrollment | *..1 | PricingPlan | Price plan selected at enrollment |
| Enrollment | 1..* | Installment | One or more payment installments |
| Installment | 1..* | Payment | Partial payments allowed |
| Course | 1..* | Cohort | A course runs in multiple cohort cycles |
| Course | 1..* | PricingPlan | Multiple pricing options per course |
| Cohort | 1..* | Session | Ordered sessions in a cohort |
| Session | 0..* | Recording | Optional recording per session |
| Session | 0..* | AttendanceRecord | One record per enrolled student per session |
| Course | 0..* | EvaluationRubric | Evaluation standards per course |
| EvaluationRubric | 1..* | EvaluationCriterion | Scoring criteria |
| Evaluation | 1..* | EvaluationScore | One score per criterion |
| Package | 1..* | PackageCourse | Package bundles multiple courses |
| Assignment | 1..* | Submission | Student submissions per assignment |
| Role | 1..* | RolePermission | Fine-grained permission assignment |
| Instructor | 1..* | InstructorTranslation | Bilingual instructor profiles |
| SiteSetting | 1..* | SiteSettingTranslation | Bilingual site configuration |

## Admissions and promotion usage

Migration `20261215024037_AddAdmissionsAndPromotions` extends pricing and enrollments. See the [client contract and operations guide](ENROLLMENT_REQUESTS_FRONTEND_GUIDE.md).

* `EnrollmentRequests` owns an identity number, student, course, selected cohort, optional plan and package, accepted JSON quote, timestamps, rowversion and review decision. `RequestEvent` stores ordered transitions and private notes. `RequestSeats` has a unique filtered index on open student/cohort pairs, including all courses in a package.
* An approved request before its deadline adds one hold per selected cohort. Activation increments the existing enrollment counter, links each seat and closes the holds in one transaction. Only the primary enrollment owns the package price, schedule and payments. Secondary enrollments reference it through BillingEnrollmentId. PlanId is optional for secondary and dedicated trial enrollments.
* `RequestReceipt` stores cash until activation. An expired or cancelled receipt without a payment becomes a cash-return liability. Returning cash records the actor and time. The original receipt remains. Activated receipts link to existing Payments and PaymentAllocations.
* `DiscountTarget` and `DiscountStudent` extend legacy ScopeEntityId with explicit target sets. `DiscountRedemptions` records each reservation, release and redemption. Existing rows retain status zero. A null AppliedAt identifies pre-upgrade rows. UsageCount is the historical floor, and new redemptions are derived from the ledger.
* `AdmissionOperation` persists successful responses per actor and client ID. `AdmissionEmail` references a committed in-app notification and retains delivery state. A periodic worker scans persistent deadlines, reminders and unsent mail.

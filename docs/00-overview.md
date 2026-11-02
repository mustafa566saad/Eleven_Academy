# Eleven Academy — Platform Overview

> **Document status:** Phase A · Living reference  
> **Audience:** Backend engineers, architects, product owner  
> **Last updated:** 2026-10-31

---

## 1. Vision

**Eleven** is a full-stack educational academy management platform built primarily for the Egyptian private-tutoring and coaching market. It enables academies to manage their instructors, courses, cohorts, enrollments, payments, and student progress from a single, unified backend.

### Core principles

| Principle | Detail |
|-----------|--------|
| **Market** | Egyptian market — prices in **EGP (Egyptian Pound)**; content in **Arabic and English** (bilingual) |
| **Backend-first** | The entire domain is modelled and exposed through a well-documented REST API. The Angular frontend is a separate, later deliverable that consumes this API. |
| **Clean architecture** | Domain → Application → Infrastructure separation; dependencies always point inward |
| **Designed for extension** | Payment gateways, file storage, live sessions, and notification channels are hidden behind interfaces — swapping providers requires no domain changes |
| **Multi-role, single codebase** | One API serves Admin, Instructor, and Student roles; dynamic RBAC is stored in the database |

---

## 2. Scope

### 2.1 In v1 — Must Build

- Public content management (bilingual, admin-editable)
- Full course catalogue: Courses, Instructors, Cohorts, Sessions
- Pricing plans (Full / Monthly installments), Packages, and Discount/Coupon rules
- Cash-only enrollment and payment with installment scheduling, partial payments, and refund tracking
- Accounts and access: ASP.NET Core Identity, JWT + refresh tokens, dynamic RBAC
- Student portal: enrollments, schedule, materials, assignments, evaluations, announcements
- Evaluation system with rubric-based scoring, strengths/weaknesses notes, visibility control
- Attendance tracking (per session, per student)
- Materials and Assignments with file/link attachments, late-policy, and grading
- Announcements and email notifications with defined trigger events
- Admin dashboard metrics (revenue, enrollments, attendance, overdue balances)
- Infrastructure: OpenAPI/Swagger, health checks, structured logging, rate limiting, soft delete, audit log, Docker

### 2.2 Designed-for-later — Not Built in v1

The following features are deliberately accounted for in the architecture (interfaces exist, schema placeholders reserved) but are **not implemented** in v1:

| Feature | Notes |
|---------|-------|
| Live online sessions (Google Meet) | `ILiveSessionProvider` interface stubbed |
| Lecture recording upload & streaming | `Recording` entity modelled; `IFileStorage` handles future video storage |
| Paymob online payment gateway | `IPaymentGateway` interface ready; cash is the only implementation in v1 |
| WhatsApp notifications | `INotificationSender` accepts future WhatsApp channel |
| Certificates with QR verification | Certificate entity designed; not generated in v1 |
| Public student skill profile | Student entity has extension points |
| Mobile app / PWA | API-first design makes this straightforward |
| Multi-sibling accounts linked to guardian | Guardian fields on student profile; full linking deferred |

---

## 3. Glossary

| Term | Definition |
|------|------------|
| **Academy** | The top-level organisation. One deployment = one Academy. Holds branding, contact info, and site-wide settings. |
| **Course** | A subject or programme offered by the Academy (e.g. "SAT Math", "IELTS Preparation"). Contains metadata, pricing plans, and belongs to one or more Instructors. |
| **Cohort** | A specific intake or class of students for a Course, defined by start/end dates and a maximum capacity (e.g. "SAT Math – Fall 2026 Group A"). Students enroll into a Cohort, not directly into a Course. |
| **Session** | A single meeting/lesson within a Cohort. Has a scheduled date/time, delivery type (in-person, online-live, recorded), location or link, and duration. |
| **Enrollment** | The record that joins a Student to a Cohort, capturing the pricing plan chosen, enrollment date, price snapshot, and current status (Active, Completed, Cancelled, Suspended). |
| **PricingPlan** | A payment structure attached to a Course — either Full (one-time) or Monthly (generates an installment schedule). Price is snapshotted at enrollment. |
| **Installment** | A single scheduled payment within a Monthly PricingPlan. Tracks amount, due date, paid date, and status (Pending, Paid, Overdue, Waived). |
| **Assignment** | A task set by an Instructor for students in a Cohort or Course, with a due date, late-submission policy, and optional file attachments. |
| **Submission** | A student's response to an Assignment — may include file uploads and/or text; records submission timestamp and late flag. |
| **Evaluation** | A scored assessment of a student's performance in a Session, graded against a Rubric. Can be marked visible/hidden from the student. |
| **Rubric** | A scoring template attached to a Course. Defines the set of Criteria against which Evaluations are scored. |
| **Criterion** | A single dimension within a Rubric (e.g. "Problem Solving", "Communication"). Has a name, description, and max score. |
| **Attendance** | A per-student, per-session record. Status is one of: Present, Absent, Late, Excused. |
| **Material** | Educational content (file or URL) attached to a Course, Cohort, or Session. Has a title, description, and access-control visibility. |
| **Announcement** | A broadcast message from Admin or Instructor directed to all students, a Course audience, or a specific Cohort. Has an optional expiry date. |
| **Package** | A bundle of two or more Courses sold together at a combined price, with its own discount logic. |
| **Discount** | A price reduction rule — either a percentage or fixed-EGP amount — with optional coupon code, usage limits, and validity window. Multiple discounts may stack (policy-controlled). |
| **Role** | A named set of permissions (e.g. Admin, Instructor, Student). Roles are stored in the database and assigned to users. |
| **Permission** | A fine-grained capability string (e.g. `courses.create`, `evaluations.view-own`) checked at API level. Permissions are attached to Roles. |
| **SiteSetting** | A key-value configuration entry managed by Admin, controlling academy name, logos, social links, hero content, contact details, and feature flags. Stored in DB; bilingual where applicable. |
| **Recording** | Metadata record for a lecture video associated with a Session. Points to a stored file (future) and controls access. Entity is modelled but upload/streaming is deferred. |
| **Guardian** | A parent or legal guardian of a student. In v1, guardian contact fields (name, phone, email, relationship) live directly on the Student profile. No separate guardian login in v1. |

---

## 4. Roles

| Role | Description | Key capabilities |
|------|-------------|-----------------|
| **Admin** | Full platform administrator | All CRUD on all entities; user management; site settings; financial reports; discount & package management; cannot be locked out (super-admin guard) |
| **Instructor** | Teaching staff | Manage own cohorts/sessions; record attendance; add materials; set assignments; submit evaluations; view own students' progress; read-only on other courses |
| **Student** | Enrolled learner | View own enrollments, schedule, installments, materials, assignments, evaluations, announcements; submit assignments; view own attendance; update own profile |

> **Note on Guardians:** There is **no separate Parent/Guardian role** in v1. Guardian contact information (name, phone, email, relationship) is stored as fields on the Student profile. A guardian communicating with the academy does so out-of-band (phone/email). Multi-sibling accounts with a unified guardian login are a post-v1 feature.

---

## 5. Key Design Decisions

The following decisions have been made at the architecture level. Each is documented in detail in the relevant design or ADR document.

1. **ASP.NET Core (.NET 8) backend** — C#, Entity Framework Core, PostgreSQL
2. **Clean Architecture** — Domain / Application / Infrastructure / Presentation layers; no circular dependencies
3. **Dynamic RBAC from database** — Roles and permissions stored and checked at runtime; not hardcoded in `[Authorize]` attributes alone
4. **JWT + Refresh Token auth** — Short-lived access tokens; refresh tokens stored server-side with rotation and revocation
5. **Price snapshotting at enrollment** — `Enrollment` stores the agreed price; changing a PricingPlan never retroactively affects live enrollments
6. **IPaymentGateway abstraction** — Cash is the only implementation in v1; Paymob plugs in without domain changes
7. **IFileStorage abstraction** — Local disk in dev/test; swap to Azure Blob / S3 / GCS for production without application changes
8. **INotificationSender abstraction** — Email (SMTP) in v1; WhatsApp and push notifications pluggable later
9. **ILiveSessionProvider abstraction** — Google Meet integration deferred but interface is defined
10. **Soft delete + Audit log** — All core entities use `IsDeleted` / `DeletedAt`; every state-changing API call writes an audit record
11. **Bilingual content** — Text fields that appear in the UI (names, descriptions, announcements) have `_Ar` / `_En` variants; locale resolved per request
12. **Cohort-level enrollment, not Course-level** — Students enroll into a specific Cohort; this enables multiple concurrent groups per course
13. **API versioning from day one** — `/api/v1/…` prefix; route-based versioning; v2 can coexist
14. **OpenAPI / Swagger** — Full schema generated; used as the contract between backend and future Angular frontend
15. **Docker-first deployment** — `Dockerfile` + `docker-compose.yml` included; 12-factor config via environment variables

---

*Next: [01-requirements.md](./01-requirements.md)*

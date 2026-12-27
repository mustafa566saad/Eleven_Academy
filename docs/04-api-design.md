# 04 – API Design Reference

> **Platform:** Eleven Academy  
> **Stack:** .NET 10 · ASP.NET Core Web API  
> **Version prefix:** `/api/v1/`  
> **Last updated:** 2026-12-15

> [!NOTE]
> **Phase A Implemented Conventions**: All authenticated student-scoped endpoints are mounted under `/api/v1/me/...` (resolving identity strictly from `ICurrentUserService.UserId`), and the default request language is Arabic (`ar`) with `?lang=` / `Accept-Language` override. For exact implemented payloads, query parameters, error codes, and per-milestone deviations, refer to the canonical milestone docs: [m3-catalog.md](m3-catalog.md), [m4-pricing.md](m4-pricing.md), [m5-enrollment.md](m5-enrollment.md), [m6-student-portal.md](m6-student-portal.md), [m7-attendance.md](m7-attendance.md), [m8-evaluations.md](m8-evaluations.md), [m9-notifications.md](m9-notifications.md), [m10-reports.md](m10-reports.md), and [m11-hardening.md](m11-hardening.md).

---

## Table of Contents

1. [Conventions](#1-conventions)
2. [Authentication & Authorization](#2-authentication--authorization)
3. [Permission Reference](#3-permission-reference)
4. [Public Endpoints](#4-public-endpoints-no-auth)
5. [Auth Endpoints](#5-auth-endpoints-no-auth)
6. [Student Endpoints](#6-student-endpoints)
7. [Instructor Endpoints](#7-instructor-endpoints)
8. [Admin Endpoints](#8-admin-endpoints)
9. [File Serving](#9-file-serving)
10. [Error Handling](#10-error-handling)

---

## 1. Conventions

### Base URL

```
https://<host>/api/v1/{module}/
```

### Pagination

All list endpoints that return potentially large result sets accept:

| Query Param | Type    | Default | Description                        |
|-------------|---------|---------|------------------------------------|
| `page`      | int     | `1`     | 1-based page number                |
| `pageSize`  | int     | `20`    | Items per page (max 100)           |
| `search`    | string  | `""`    | Full-text search term              |
| `sortBy`    | string  | `""`    | Field name to sort by              |
| `sortDesc`  | bool    | `false` | Descending order when `true`       |

Paginated responses always return a wrapper:

```json
{
  "data": [ ... ],
  "page": 1,
  "pageSize": 20,
  "totalCount": 150,
  "totalPages": 8
}
```

### Localization / Language

- Via header: `Accept-Language: ar`
- Via query param: `?lang=ar`
- Defaults to `en` when omitted
- Lang-aware endpoints return translated fields (`title`, `description`, etc.) in the requested language; falls back to `en` if translation is missing

### Date & Time

- All dates/times in API payloads are **ISO 8601 UTC** (`2025-09-01T10:00:00Z`)
- Client is responsible for converting to display timezone (`Africa/Cairo`, UTC+2/+3)

### Currency

- All monetary values are **EGP** (Egyptian Pound)
- Represented as `decimal` in JSON (e.g., `"price": 1500.00`)

### File Downloads

- Materials, attachments, recordings: **presigned URL** (short-lived, e.g. 15 min)
- Or served via `/api/v1/files/{**key}` with an authorization check (see §9)

### Soft Deletion

- Soft-deleted records are **hidden from all endpoints by default**
- Admin list endpoints accept `?includeDeleted=true` to include them
- Soft-deleted records in responses include `"deletedAt": "<ISO timestamp>"`

---

## 2. Authentication & Authorization

### Bearer JWT

Every protected endpoint requires:

```
Authorization: Bearer <access_token>
```

### Token Lifecycle

| Token         | Lifetime  | Notes                                   |
|---------------|-----------|-----------------------------------------|
| Access Token  | 15 min    | Short-lived JWT; contains claims        |
| Refresh Token | 30 days   | Stored server-side; rotated on use      |

### Roles

| Role       | Description                                  |
|------------|----------------------------------------------|
| `Student`  | Enrolled learner; sees own data only         |
| `Instructor` | Teaches assigned cohorts                  |
| `Admin`    | Full platform access; permission-gated       |
| `SuperAdmin` | All permissions, cannot be restricted     |

---

## 3. Permission Reference

Admin actions are gated by fine-grained permissions. The table below lists all permission identifiers used throughout this document.

| Permission Key                  | Description                              |
|---------------------------------|------------------------------------------|
| `users.read`                    | View user list and profiles              |
| `users.write`                   | Create / edit users                      |
| `users.delete`                  | Delete users                             |
| `users.activate`                | Activate / deactivate accounts           |
| `roles.manage`                  | CRUD roles and assign permissions        |
| `instructors.read`              | View instructor profiles                 |
| `instructors.write`             | Create / edit instructors                |
| `instructors.delete`            | Delete instructor records                |
| `courses.read`                  | View course list and details             |
| `courses.write`                 | Create / edit / reorder courses          |
| `courses.delete`                | Delete (soft) courses                    |
| `cohorts.read`                  | View cohorts                             |
| `cohorts.write`                 | Create / edit cohorts                    |
| `cohorts.delete`                | Delete cohorts                           |
| `sessions.read`                 | View sessions                            |
| `sessions.write`                | Create / edit sessions and recordings    |
| `sessions.delete`               | Delete sessions                          |
| `pricing.read`                  | View pricing plans, packages, discounts  |
| `pricing.write`                 | Create / edit pricing artifacts          |
| `pricing.delete`                | Delete pricing artifacts                 |
| `enrollments.read`              | View enrollments                         |
| `enrollments.write`             | Create / update enrollment status        |
| `enrollments.delete`            | Delete enrollments                       |
| `payments.read`                 | View payment records                     |
| `payments.write`                | Record / edit payments                   |
| `payments.refund`               | Issue refunds                            |
| `content.read`                  | View CMS content (gallery, FAQ, etc.)    |
| `content.write`                 | Create / edit CMS content                |
| `content.delete`                | Delete CMS content                       |
| `settings.read`                 | View site settings                       |
| `settings.write`                | Update site settings                     |
| `site-settings.manage`          | Manage and update bilingual site settings |
| `gallery.manage`                | Upload, reorder, and delete gallery images |
| `testimonials.manage`           | Manage bilingual student testimonials    |
| `faq.manage`                    | Manage bilingual FAQ items               |
| `announcements.read`            | View announcements                       |
| `announcements.write`           | Create / edit / publish announcements    |
| `announcements.delete`          | Delete announcements                     |
| `reports.view`                  | Access dashboard and reports             |
| `files.admin`                   | Access any file regardless of enrollment |
| `files.read.any`                | Read and stream any stored file          |

---

## 4. Public Endpoints (No Auth)

Base path: `/api/v1/public/`

All endpoints in this section require **no authentication**.

### 4.1 Academy Info

| Method | Path                          | Description                                                          |
|--------|-------------------------------|----------------------------------------------------------------------|
| GET    | `/api/v1/public/academy-info` | Returns about text, hero content, working hours from `SiteSettings`. Lang-aware via `Accept-Language` / `?lang=`. |
| GET    | `/api/v1/public/contact`      | Phone, WhatsApp, email, address, map link, social media links.       |
| GET    | `/api/v1/public/gallery`      | Photo gallery items (ordered, includes image URL + alt text).         |
| GET    | `/api/v1/public/testimonials` | Paginated testimonials list.                                          |
| GET    | `/api/v1/public/faq`          | Paginated FAQ items. Lang-aware.                                      |

#### Sample Response — `GET /api/v1/public/academy-info`

```json
{
  "heroTitle": "Eleven Academy",
  "heroSubtitle": "Empowering the next generation",
  "aboutText": "...",
  "workingHours": [
    { "day": "Sunday", "open": "09:00", "close": "21:00" }
  ],
  "lang": "en"
}
```

---

### 4.2 Courses (Public)

| Method | Path                               | Query Params             | Description                                                  |
|--------|------------------------------------|--------------------------|--------------------------------------------------------------|
| GET    | `/api/v1/public/courses`           | `?level=`, `?instructorId=`, + pagination | Paginated list of published courses with summary info.  |
| GET    | `/api/v1/public/courses/{slug}`    | —                        | Course detail: description, instructors, active pricing plans, packages. Returns `404` if not published. |
| GET    | `/api/v1/public/instructors`       | —                        | List of public-facing instructor profiles.                   |
| GET    | `/api/v1/public/packages`          | —                        | Active packages with included courses and pricing.           |

#### Sample Response — `GET /api/v1/public/courses/{slug}`

```json
{
  "id": "uuid",
  "slug": "advanced-math",
  "title": "Advanced Mathematics",
  "level": "Advanced",
  "thumbnailUrl": "https://...",
  "description": "...",
  "instructors": [
    { "id": "uuid", "name": "Ahmed Hassan", "photoUrl": "https://..." }
  ],
  "pricingPlans": [
    { "id": "uuid", "label": "Full Course", "price": 1500.00, "currency": "EGP", "installmentsAllowed": true }
  ],
  "packages": []
}
```

---

## 5. Auth Endpoints (No Auth)

Base path: `/api/v1/auth/`

Each API process tracks separate sliding windows per client IP in memory. The default window is one minute (`RateLimiting:AuthWindowMinutes`). Requests count before body validation.

| Route group | Requests per window | Setting under `RateLimiting` |
|---|---:|---|
| login | 5 | `LoginPermitLimit` |
| refresh | 10 | `RefreshPermitLimit` |
| forgot-password | 3 | `ForgotPasswordPermitLimit` |
| confirm-email and resend-confirmation together | 10 | Twice `AuthPermitLimit` |
| Remaining auth routes together | 5 | `AuthPermitLimit` |

On HTTP 429, read the CORS-exposed `Retry-After` header in seconds. Wait before retrying the affected group. If the limiter provides no estimate, the API returns the full window. The `application/problem+json` body includes localized `title` and `detail`, `status` and the request path in `instance`.

| Method | Path                                 | Body Fields                                                     | Description                            |
|--------|--------------------------------------|-----------------------------------------------------------------|----------------------------------------|
| POST   | `/api/v1/auth/register`              | `firstName`, `lastName`, `email`, `address` (required, max 300), `phone` (required, 7–15 digits), `password`          | Returns 200 with { requiresEmailConfirmation: true } and sends a link. No session. Duplicate email returns 409 (Auth.EmailAlreadyExists). Registration and resend return 503 when mail delivery is disabled. Enable SMTP before rollout. |
| POST   | `/api/v1/auth/login`                 | `email`, `password`                                             | Requires verified email (403 Auth.EmailNotConfirmed). Returns `{ accessToken, refreshToken, expiresAt, user }` |
| POST   | `/api/v1/auth/refresh`               | `refreshToken`                                                  | Returns new token pair. Old refresh token invalidated. |
| POST   | `/api/v1/auth/logout`                | `refreshToken`                                                  | Revokes the refresh token. Returns `204`. |
| POST   | `/api/v1/auth/forgot-password`       | `email`                                                         | Sends reset link. Always returns `200` (no enumeration). |
| POST   | `/api/v1/auth/reset-password`        | `token`, `email`, `newPassword`                                 | Validates token and updates password.  |
| POST   | `/api/v1/auth/confirm-email`         | `userId`, `token`                                               | Confirms email address.                |
| POST   | `/api/v1/auth/resend-confirmation`   | `email`                                                         | Resends confirmation email.            |

#### Login Response

```json
{
  "accessToken": "eyJ...",
  "refreshToken": "abc123...",
  "expiresIn": 900,
  "tokenType": "Bearer"
}
```

---

## 6. Student Endpoints

Base path: `/api/v1/student/`

**Auth:** Bearer JWT required · **Scope:** Own data only

| Permission | Value   |
|------------|---------|
| Required   | Role: `Student` (or higher) |
| Data scope | Current authenticated user only |

---

### 6.1 Profile

| Method | Path                              | Description                                  |
|--------|-----------------------------------|----------------------------------------------|
| GET    | `/api/v1/student/profile`         | Current student's profile.                   |
| PUT    | `/api/v1/student/profile`         | Update name, phone, avatar, etc.             |
| PUT    | `/api/v1/student/profile/password`| Change password. Body: `{ currentPassword, newPassword }` |

---

### 6.2 Enrollments & Schedule

| Method | Path                                   | Query Params     | Description                                                         |
|--------|----------------------------------------|------------------|---------------------------------------------------------------------|
| GET    | `/api/v1/student/enrollments`          | pagination       | List student's enrollments with status (`Active`, `Completed`, `Suspended`). |
| GET    | `/api/v1/student/enrollments/{id}`     | —                | Detail: cohort info, sessions list, installment schedule.           |
| GET    | `/api/v1/student/schedule`             | —                | Upcoming sessions across all active enrollments, ordered by date.   |

---

### 6.3 Payments

| Method | Path                             | Query Params     | Description                              |
|--------|----------------------------------|------------------|------------------------------------------|
| GET    | `/api/v1/student/installments`   | `?status=`       | All installments: `Pending`, `Paid`, `Overdue`. |
| GET    | `/api/v1/student/payments`       | pagination       | Full payment history.                    |

---

### 6.4 Materials & Assignments

| Method | Path                                                   | Query Params        | Description                                                  |
|--------|--------------------------------------------------------|---------------------|--------------------------------------------------------------|
| GET    | `/api/v1/student/enrollments/{id}/materials`           | —                   | Materials for the enrollment's cohort/course/sessions. Returns presigned URLs. |
| GET    | `/api/v1/student/assignments`                          | `?status=Pending\|Submitted\|Graded` | Assignments across all enrollments. Paginated. |
| GET    | `/api/v1/student/assignments/{id}`                     | —                   | Assignment detail: description, deadline, attachments.       |
| POST   | `/api/v1/student/assignments/{id}/submit`              | —                   | Submit answer text + file attachments (`multipart/form-data`). Returns `201`. |
| PUT    | `/api/v1/student/assignments/{id}/submit`              | —                   | Update submission before deadline. Returns `200`.            |
| GET    | `/api/v1/student/assignments/{id}/submission`          | —                   | Student's own submission detail including grade if graded.   |

---

### 6.5 Evaluations

| Method | Path                                       | Query Params   | Description                                                  |
|--------|--------------------------------------------|----------------|--------------------------------------------------------------|
| GET    | `/api/v1/student/evaluations`              | `?cohortId=`, pagination | Paginated list of evaluations for the student.    |
| GET    | `/api/v1/student/evaluations/{id}`         | —              | Detail with scores broken down per evaluation criterion.     |
| GET    | `/api/v1/student/evaluations/progress`     | —              | Chart-ready dataset: scores over time per criterion.         |

#### Progress Response Shape

```json
{
  "criteria": ["Participation", "Assignments", "Quizzes"],
  "series": [
    {
      "criterion": "Participation",
      "points": [
        { "date": "2025-09-01", "score": 8.5 },
        { "date": "2025-09-15", "score": 9.0 }
      ]
    }
  ]
}
```

---

### 6.6 Attendance

| Method | Path                           | Query Params | Description                                  |
|--------|--------------------------------|--------------|----------------------------------------------|
| GET    | `/api/v1/student/attendance`   | `?cohortId=` | Attendance records with session date, status (`Present`, `Absent`, `Late`, `Excused`). |

---

### 6.7 Notifications & Announcements

| Method | Path                                          | Query Params          | Description                                  |
|--------|-----------------------------------------------|-----------------------|----------------------------------------------|
| GET    | `/api/v1/student/notifications`               | `?isRead=`, pagination| Paginated notifications.                     |
| PUT    | `/api/v1/student/notifications/{id}/read`     | —                     | Mark single notification as read. `204`.     |
| PUT    | `/api/v1/student/notifications/read-all`      | —                     | Mark all notifications read. `204`.          |
| GET    | `/api/v1/student/announcements`               | `?cohortId=`, `?courseId=` | Announcements relevant to the student.  |

---

## 7. Instructor Endpoints

Base path: `/api/v1/instructor/`

**Auth:** Bearer JWT required · **Scope:** Own assigned cohorts only

| Permission | Value   |
|------------|---------|
| Required   | Role: `Instructor` (or higher) |
| Data scope | Cohorts where instructor is assigned |

---

### 7.1 Cohorts & Students

| Method | Path                                          | Description                                      |
|--------|-----------------------------------------------|--------------------------------------------------|
| GET    | `/api/v1/instructor/cohorts`                  | List cohorts assigned to the current instructor. |
| GET    | `/api/v1/instructor/cohorts/{id}/students`    | Enrolled students in cohort.                     |
| GET    | `/api/v1/instructor/cohorts/{id}/sessions`    | Session list for cohort.                         |
| GET    | `/api/v1/instructor/cohorts/{id}/attendance`  | Aggregated attendance for cohort.                |

---

### 7.2 Attendance

| Method | Path                                                    | Body                                         | Description                                       |
|--------|---------------------------------------------------------|----------------------------------------------|---------------------------------------------------|
| POST   | `/api/v1/instructor/sessions/{id}/attendance`           | Array of `{ studentId, status }`             | Bulk mark attendance for a session. Returns `201`. |
| PUT    | `/api/v1/instructor/sessions/{id}/attendance/{studentId}` | `{ status }`                               | Update individual attendance record. `200`.       |

`status` values: `Present` · `Absent` · `Late` · `Excused`

---

### 7.3 Materials

| Method | Path                                  | Description                                                       |
|--------|---------------------------------------|-------------------------------------------------------------------|
| POST   | `/api/v1/instructor/materials`        | Upload material (`multipart/form-data`) or provide external link. Returns `201`. |
| GET    | `/api/v1/instructor/materials`        | List materials uploaded by the current instructor.                |
| DELETE | `/api/v1/instructor/materials/{id}`   | Soft-delete own material. `204`.                                  |

---

### 7.4 Assignments

| Method | Path                                                              | Description                                     |
|--------|-------------------------------------------------------------------|-------------------------------------------------|
| POST   | `/api/v1/instructor/cohorts/{id}/assignments`                     | Create assignment for cohort. Returns `201`.    |
| GET    | `/api/v1/instructor/cohorts/{id}/assignments`                     | List assignments for cohort.                    |
| PUT    | `/api/v1/instructor/assignments/{id}`                             | Update assignment.                              |
| DELETE | `/api/v1/instructor/assignments/{id}`                             | Soft-delete assignment. `204`.                  |
| GET    | `/api/v1/instructor/assignments/{id}/submissions`                 | All student submissions for the assignment.     |
| PUT    | `/api/v1/instructor/assignments/{id}/submissions/{studentId}/grade` | Grade submission: `{ score, feedback }`. `200`. |

---

### 7.5 Evaluations

| Method | Path                               | Query Params              | Description                                      |
|--------|------------------------------------|---------------------------|--------------------------------------------------|
| POST   | `/api/v1/instructor/evaluations`   | —                         | Create evaluation entry for a student in a cohort. `201`. |
| PUT    | `/api/v1/instructor/evaluations/{id}` | —                      | Update evaluation scores.                        |
| GET    | `/api/v1/instructor/evaluations`   | `?cohortId=`, `?studentId=` | List evaluations created by this instructor.  |

---

## 8. Admin Endpoints

Base path: `/api/v1/admin/`

**Auth:** Bearer JWT required · **Scope:** Platform-wide · **Access:** Permission-checked per operation

---

### 8.1 Users & Roles

#### Users

| Method | Path                               | Query Params                          | Required Permission        | Description                          |
|--------|------------------------------------|---------------------------------------|----------------------------|--------------------------------------|
| GET    | `/api/v1/admin/users`              | `?role=`, `?isActive=`, `?search=`, pagination | `users.read`   | Paginated user list.                 |
| POST   | `/api/v1/admin/users`              | —                                     | `users.write`              | Create student or instructor account. `201`. |
| GET    | `/api/v1/admin/users/{id}`         | —                                     | `users.read`               | User detail.                         |
| PUT    | `/api/v1/admin/users/{id}`         | —                                     | `users.write`              | Update user profile.                 |
| POST   | `/api/v1/admin/users/{id}/activate`| —                                     | `users.activate`           | Activate account. `204`.             |
| POST   | `/api/v1/admin/users/{id}/deactivate` | —                                  | `users.activate`           | Deactivate account. `204`.           |
| DELETE | `/api/v1/admin/users/{id}`         | —                                     | `users.delete`             | Soft-delete user. `204`.             |

#### Roles & Permissions

| Method | Path                                   | Required Permission | Description                              |
|--------|----------------------------------------|---------------------|------------------------------------------|
| GET    | `/api/v1/admin/roles`                  | `roles.manage`      | List all roles.                          |
| POST   | `/api/v1/admin/roles`                  | `roles.manage`      | Create role. `201`.                      |
| PUT    | `/api/v1/admin/roles/{id}`             | `roles.manage`      | Update role name/description.            |
| DELETE | `/api/v1/admin/roles/{id}`             | `roles.manage`      | Delete role (cannot delete system roles). `204`. |
| GET    | `/api/v1/admin/permissions`            | `roles.manage`      | List all available permission keys.      |
| PUT    | `/api/v1/admin/roles/{id}/permissions` | `roles.manage`      | Replace permission set for role. Body: `{ permissions: ["users.read", ...] }`. |

---

### 8.2 Instructors

| Method | Path                                      | Required Permission     | Description                                |
|--------|-------------------------------------------|-------------------------|--------------------------------------------|
| GET    | `/api/v1/admin/instructors`               | `instructors.read`      | Paginated instructor list with active filter. |
| POST   | `/api/v1/admin/instructors`               | `instructors.write`     | Create instructor profile. `201`.          |
| GET    | `/api/v1/admin/instructors/{id}`          | `instructors.read`      | Instructor detail.                         |
| PUT    | `/api/v1/admin/instructors/{id}`          | `instructors.write`     | Update instructor info.                    |
| DELETE | `/api/v1/admin/instructors/{id}`          | `instructors.delete`    | Soft-delete instructor (fails 409 if dependencies exist). `204`. |
| PUT    | `/api/v1/admin/instructors/reorder`       | `instructors.write`     | Scoped atomic reordering of display order. `200`. |
| POST   | `/api/v1/admin/instructors/{id}/photo`    | `instructors.write`     | Upload/replace photo (`multipart/form-data`). `200`. |
| DELETE | `/api/v1/admin/instructors/{id}/photo`    | `instructors.write`     | Delete photo and clear key. `204`.         |

---

### 8.3 Courses

| Method | Path                                               | Query Params         | Required Permission  | Description                                       |
|--------|----------------------------------------------------|----------------------|----------------------|---------------------------------------------------|
| GET    | `/api/v1/admin/courses`                            | `?includeDeleted=`, pagination | `courses.read` | Paginated course list.                       |
| POST   | `/api/v1/admin/courses`                            | —                    | `courses.write`      | Create course. `201` + `Location` header.         |
| GET    | `/api/v1/admin/courses/{id}`                       | —                    | `courses.read`       | Course detail with full config.                   |
| PUT    | `/api/v1/admin/courses/{id}`                       | —                    | `courses.write`      | Update course fields.                             |
| DELETE | `/api/v1/admin/courses/{id}`                       | —                    | `courses.delete`     | Soft-delete course. `204`.                        |
| PUT    | `/api/v1/admin/courses/{id}/thumbnail`             | —                    | `courses.write`      | Upload thumbnail (`multipart/form-data`). `200`.  |
| POST   | `/api/v1/admin/courses/{id}/instructors`           | —                    | `courses.write`      | Assign instructor to course. Body: `{ instructorId }`. `201`. |
| DELETE | `/api/v1/admin/courses/{id}/instructors/{instructorId}` | —               | `courses.write`      | Unassign instructor. `204`.                       |
| PUT    | `/api/v1/admin/courses/reorder`                    | —                    | `courses.write`      | Set display order. Body: `[ { id, order } ]`. `204`. |

---

### 8.4 Cohorts

| Method | Path                                          | Required Permission | Description                                   |
|--------|-----------------------------------------------|---------------------|-----------------------------------------------|
| GET    | `/api/v1/admin/courses/{courseId}/cohorts`    | `cohorts.read`      | List cohorts for a course.                    |
| POST   | `/api/v1/admin/courses/{courseId}/cohorts`    | `cohorts.write`     | Create cohort. `201`.                         |
| GET    | `/api/v1/admin/cohorts/{id}`                  | `cohorts.read`      | Cohort detail (status, schedule, instructors). |
| PUT    | `/api/v1/admin/cohorts/{id}`                  | `cohorts.write`     | Update cohort.                                |
| DELETE | `/api/v1/admin/cohorts/{id}`                  | `cohorts.delete`    | Soft-delete cohort. `204`.                    |

---

### 8.5 Sessions

| Method | Path                                          | Required Permission | Description                                     |
|--------|-----------------------------------------------|---------------------|-------------------------------------------------|
| GET    | `/api/v1/admin/cohorts/{cohortId}/sessions`   | `sessions.read`     | List sessions for a cohort.                     |
| POST   | `/api/v1/admin/cohorts/{cohortId}/sessions`   | `sessions.write`    | Create session. `201`.                          |
| GET    | `/api/v1/admin/sessions/{id}`                 | `sessions.read`     | Session detail.                                 |
| PUT    | `/api/v1/admin/sessions/{id}`                 | `sessions.write`    | Update session (time, topic, notes).            |
| DELETE | `/api/v1/admin/sessions/{id}`                 | `sessions.delete`   | Soft-delete session. `204`.                     |
| POST   | `/api/v1/admin/sessions/{id}/recordings`      | `sessions.write`    | Attach recording metadata (URL, duration). `201`. |

---

### 8.6 Pricing & Packages

#### Pricing Plans

| Method | Path                                             | Required Permission | Description                          |
|--------|--------------------------------------------------|---------------------|--------------------------------------|
| GET    | `/api/v1/admin/courses/{courseId}/pricing-plans` | `pricing.read`      | List pricing plans for a course.     |
| POST   | `/api/v1/admin/courses/{courseId}/pricing-plans` | `pricing.write`     | Create pricing plan. `201`.          |
| PUT    | `/api/v1/admin/pricing-plans/{id}`               | `pricing.write`     | Update pricing plan.                 |
| DELETE | `/api/v1/admin/pricing-plans/{id}`               | `pricing.delete`    | Soft-delete pricing plan. `204`.     |

#### Packages

| Method | Path                        | Required Permission | Description                    |
|--------|-----------------------------|---------------------|--------------------------------|
| GET    | `/api/v1/admin/packages`    | `pricing.read`      | List all packages.             |
| POST   | `/api/v1/admin/packages`    | `pricing.write`     | Create package. `201`.         |
| PUT    | `/api/v1/admin/packages/{id}` | `pricing.write`   | Update package.                |
| DELETE | `/api/v1/admin/packages/{id}` | `pricing.delete`  | Soft-delete package. `204`.    |

#### Discounts

| Method | Path                         | Required Permission | Description                    |
|--------|------------------------------|---------------------|--------------------------------|
| GET    | `/api/v1/admin/discounts`    | `pricing.read`      | List discount rules.           |
| POST   | `/api/v1/admin/discounts`    | `pricing.write`     | Create discount. `201`.        |
| PUT    | `/api/v1/admin/discounts/{id}` | `pricing.write`  | Update discount.               |
| DELETE | `/api/v1/admin/discounts/{id}` | `pricing.delete` | Soft-delete discount. `204`.   |

#### Price Calculator

| Method | Path                              | Required Permission | Description                                                   |
|--------|-----------------------------------|---------------------|---------------------------------------------------------------|
| POST   | `/api/v1/admin/pricing/calculate` | `pricing.read`      | Preview final price for a given plan + applicable discounts. Body: `{ pricingPlanId, discountIds[] }` |

---

### 8.7 Enrollments & Payments

#### Enrollments

| Method | Path                                          | Query Params                           | Required Permission     | Description                                     |
|--------|-----------------------------------------------|----------------------------------------|-------------------------|-------------------------------------------------|
| GET    | `/api/v1/admin/enrollments`                   | `?userId=`, `?cohortId=`, `?status=`, pagination | `enrollments.read` | Paginated enrollment list.                 |
| POST   | `/api/v1/admin/enrollments`                   | —                                      | `enrollments.write`     | Create enrollment for a student. `201`.         |
| GET    | `/api/v1/admin/enrollments/{id}`              | —                                      | `enrollments.read`      | Enrollment detail with installments.            |
| PUT    | `/api/v1/admin/enrollments/{id}/status`       | —                                      | `enrollments.write`     | Update status (`Active`, `Suspended`, `Completed`). `200`. |
| DELETE | `/api/v1/admin/enrollments/{id}`              | —                                      | `enrollments.delete`    | Soft-delete enrollment. `204`.                  |
| GET    | `/api/v1/admin/enrollments/{id}/installments` | —                                      | `payments.read`         | List installments for enrollment.               |

#### Payments

| Method | Path                                          | Required Permission | Description                                    |
|--------|-----------------------------------------------|---------------------|------------------------------------------------|
| POST   | `/api/v1/admin/installments/{id}/payments`    | `payments.write`    | Record cash payment against installment. `201`. |
| PUT    | `/api/v1/admin/payments/{id}`                 | `payments.write`    | Edit payment record (amount, date, notes).     |
| POST   | `/api/v1/admin/payments/{id}/refund`          | `payments.refund`   | Mark payment as refunded. `200`.               |

---

### 8.8 Content & Site Settings

#### Public Site Settings

| Method | Path                                                  | Required Permission | Description                                  |
|--------|-------------------------------------------------------|---------------------|----------------------------------------------|
| GET    | `/api/v1/site-settings`                               | Anonymous           | Public site settings resolved for current language as key/value map. |

#### Admin Site Settings

| Method | Path                                                  | Required Permission   | Description                                  |
|--------|-------------------------------------------------------|-----------------------|----------------------------------------------|
| GET    | `/api/v1/admin/site-settings`                         | `site-settings.manage`| List all site settings with full bilingual translations. `200`. |
| GET    | `/api/v1/admin/site-settings/{key}`                   | `site-settings.manage`| Get setting by key with full bilingual translations. `200`. |
| POST   | `/api/v1/admin/site-settings`                         | `site-settings.manage`| Create a new bilingual site setting. Body: `{ key, valueType, value, isPublic, description, translations: [{ languageCode, value }] }`. `200`. |
| PUT    | `/api/v1/admin/site-settings/{key}`                   | `site-settings.manage`| Update a setting and its translations. Body: `{ valueType, value, isPublic, description, translations: [...] }`. `200`. |
| DELETE | `/api/v1/admin/site-settings/{key}`                   | `site-settings.manage`| Delete a site setting by key. `204`. |

#### Public Gallery

| Method | Path                             | Required Permission | Description                                    |
|--------|----------------------------------|---------------------|------------------------------------------------|
| GET    | `/api/v1/gallery`                | Anonymous           | List public gallery images ordered by DisplayOrder with file URLs. `200`. |

#### Admin Gallery

| Method | Path                             | Required Permission | Description                                    |
|--------|----------------------------------|---------------------|------------------------------------------------|
| GET    | `/api/v1/admin/gallery`          | `gallery.manage`    | List all gallery images for administration. `200`. |
| POST   | `/api/v1/admin/gallery`          | `gallery.manage`    | Upload gallery image (`multipart/form-data`), appended at end of order. `201`. |
| PUT    | `/api/v1/admin/gallery/reorder`  | `gallery.manage`    | Atomically reorder gallery items. Body: `[ "id1", "id2" ]` or `{ ids: [...] }`. `200`. |
| DELETE | `/api/v1/admin/gallery/{id}`     | `gallery.manage`    | Delete gallery item row and remove stored file. `204`. |

#### Public Testimonials

| Method | Path                     | Required Permission | Description                                                                                                   |
|--------|--------------------------|---------------------|---------------------------------------------------------------------------------------------------------------|
| GET    | `/api/v1/testimonials`   | Anonymous           | List published testimonials resolved for requested language (`?lang=`, `Accept-Language`, fallback `ar`). `200`. |

#### Admin Testimonials

| Method | Path                                 | Required Permission    | Description                                                                                 |
|--------|--------------------------------------|------------------------|---------------------------------------------------------------------------------------------|
| GET    | `/api/v1/admin/testimonials`         | `testimonials.manage`  | List all testimonials for administration (including unpublished items and raw translations). `200`. |
| GET    | `/api/v1/admin/testimonials/{id}`    | `testimonials.manage`  | Get a testimonial by ID with bilingual translations. `200`.                                  |
| POST   | `/api/v1/admin/testimonials`         | `testimonials.manage`  | Create a testimonial (`ar` required, `en` optional with fallback). `201`.                  |
| PUT    | `/api/v1/admin/testimonials/{id}`    | `testimonials.manage`  | Update a testimonial and its translations. `200`.                                           |
| DELETE | `/api/v1/admin/testimonials/{id}`    | `testimonials.manage`  | Delete a testimonial. `204`.                                                                |

#### Public FAQ

| Method | Path                     | Required Permission | Description                                                                                                   |
|--------|--------------------------|---------------------|---------------------------------------------------------------------------------------------------------------|
| GET    | `/api/v1/faq`            | Anonymous           | List published FAQ items resolved for requested language (`?lang=`, `Accept-Language`, fallback `ar`). `200`. |

#### Admin FAQ

| Method | Path                                 | Required Permission    | Description                                                                                 |
|--------|--------------------------------------|------------------------|---------------------------------------------------------------------------------------------|
| GET    | `/api/v1/admin/faq`                  | `faq.manage`           | List all FAQ items for administration (including unpublished items and raw translations). `200`. |
| GET    | `/api/v1/admin/faq/{id}`             | `faq.manage`           | Get a FAQ item by ID with bilingual translations. `200`.                                     |
| POST   | `/api/v1/admin/faq`                  | `faq.manage`           | Create a FAQ item (`ar` required, `en` optional with fallback). `201`.                     |
| PUT    | `/api/v1/admin/faq/{id}`             | `faq.manage`           | Update a FAQ item and its translations. `200`.                                              |
| DELETE | `/api/v1/admin/faq/{id}`             | `faq.manage`           | Delete a FAQ item. `204`.                                                                   |

---

### 8.9 Announcements

| Method | Path                                        | Required Permission       | Description                                      |
|--------|---------------------------------------------|---------------------------|--------------------------------------------------|
| GET    | `/api/v1/admin/announcements`               | `announcements.read`      | List all announcements (paginated).              |
| POST   | `/api/v1/admin/announcements`               | `announcements.write`     | Create announcement (draft). `201`.              |
| PUT    | `/api/v1/admin/announcements/{id}`          | `announcements.write`     | Update announcement.                             |
| DELETE | `/api/v1/admin/announcements/{id}`          | `announcements.delete`    | Soft-delete. `204`.                              |
| POST   | `/api/v1/admin/announcements/{id}/publish`  | `announcements.write`     | Publish and notify target audience. `200`.       |

---

### 8.10 Dashboard & Reports

| Method | Path                                   | Query Params       | Required Permission | Description                                          |
|--------|----------------------------------------|--------------------|---------------------|------------------------------------------------------|
| GET    | `/api/v1/admin/dashboard`              | —                  | `reports.view`      | Summary KPIs: total students, active enrollments, revenue MTD, upcoming sessions. |
| GET    | `/api/v1/admin/reports/revenue`        | `?from=&to=`       | `reports.view`      | Revenue breakdown by period (daily/weekly/monthly).  |
| GET    | `/api/v1/admin/reports/enrollments`    | `?from=&to=`       | `reports.view`      | Enrollment trends over time.                         |
| GET    | `/api/v1/admin/reports/attendance`     | `?cohortId=`       | `reports.view`      | Attendance rates per cohort.                         |
| GET    | `/api/v1/admin/reports/overdue`        | pagination         | `reports.view`      | List of overdue installments with student contacts.  |

#### Dashboard Response Shape

```json
{
  "totalStudents": 420,
  "activeEnrollments": 318,
  "revenueMtd": 125000.00,
  "currency": "EGP",
  "upcomingSessionsToday": 4,
  "pendingInstallments": 23,
  "overdueInstallments": 7
}
```

---

## 9. File Serving

```
GET /api/v1/files/{**key}
```

A catch-all streaming route that delivers files from storage with **authorization checks** performed server-side before delivery.

### Access Rules & Conventions

- **Public Files (`public/`)**: Any storage key prefixed with `public/` (e.g. `public/gallery/banner.png`) is accessible anonymously without authentication. The endpoint sends `Cache-Control: public, max-age=86400`.
- **Private Files**: Any key not prefixed with `public/` requires authentication:
  - If the user is unauthenticated, returns `401 Unauthorized` with `Cache-Control: private, no-store`.
  - If the user possesses the `files.read.any` permission (or `files.admin`), access is granted immediately.
  - Otherwise, evaluates registered `IFileAccessRule` implementations. If a matching rule grants access, the file is streamed. If no rule grants access, returns `403 Forbidden`.
- **Security Validation**: Keys containing path traversal sequences (`..`), backslashes (`\`), colons (`:`), or starting with `/` are rejected with `400 Bad Request` (RFC 7807 ProblemDetails).
- **Missing Files**: Returns `404 Not Found` if the key does not exist on disk.

### Response

- On success: streams file with matching `Content-Type` determined by file extension and byte-range processing enabled.
- `400 Bad Request` for invalid keys or path traversal.
- `401 Unauthorized` if private and unauthenticated.
- `403 Forbidden` if private and unauthorized.
- `404 Not Found` if the key does not exist.

---

## 10. Error Handling

All error responses follow **RFC 7807 ProblemDetails**:

```json
{
  "type": "https://tools.ietf.org/html/rfc7807",
  "title": "Validation Failed",
  "status": 422,
  "detail": "One or more fields failed validation.",
  "errors": {
    "email": ["'Email' is not a valid email address."],
    "password": ["'Password' must be at least 8 characters."]
  },
  "traceId": "00-abc123-def456-00"
}
```

### HTTP Status Code Summary

| Status | When Used                                                               |
|--------|-------------------------------------------------------------------------|
| 200    | Successful read or update with response body                            |
| 201    | Resource created; includes `Location: /api/v1/.../new-id` header        |
| 204    | Successful operation with no response body (delete, mark-read, etc.)    |
| 400    | Bad request (malformed JSON, invalid query params)                      |
| 401    | Missing or invalid Bearer token                                         |
| 403    | Authenticated but insufficient permissions                              |
| 404    | Resource not found (or soft-deleted, if caller lacks admin scope)       |
| 409    | Conflict (duplicate email, overlapping session, etc.)                   |
| 422    | Validation failure (FluentValidation errors in `errors` map)            |
| 429    | Rate limit exceeded (auth endpoints)                                    |
| 500    | Unhandled server error; `traceId` provided for correlation              |

### Validation Error Shape

Validation errors (`422`) always populate the `errors` dictionary with field-level messages compatible with FluentValidation output and ASP.NET Core model binding.

---

*End of API Design Reference — Phase A*

## Enrollment requests, trials and advanced pricing

The [frontend integration guide](ENROLLMENT_REQUESTS_FRONTEND_GUIDE.md) and [Swagger export](openapi-updated.json) cover the public course availability, pricing and package routes, student requests, administrative review and cash handling, cohort trial setting, and discount management and reporting. They supersede earlier pricing window and scope descriptions. Existing enrollment and payment paths remain available. Scope 3 remains Plan and cohort targeting uses 5.

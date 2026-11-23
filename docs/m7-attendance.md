# M7 – Attendance

This document describes the Attendance subsystem delivered in Milestone 7 (`M7-T1` through `M7-T9`).

---

## 1. Business Rules

1. **Trackable sessions**: Only `Live` and `InPerson` sessions with a `StartsAt` timestamp are trackable. `Recorded` sessions are rejected with `409 Attendance.SessionNotTrackable`. Soft-deleted sessions are excluded globally.
2. **Start-time gate**: Attendance cannot be marked before a session starts (`now < StartsAt` → `409 Attendance.SessionNotStarted`). All time checks use `IDateTimeProvider`.
3. **Active roster for marking**: Only students with `EnrollmentStatus.Active` in the session's cohort may be marked. Submitting unknown or non-Active student IDs returns `400 ValidationProblemDetails` keyed by `entries[i].studentId`.
4. **Full first take, subset later**: The first bulk `PUT` for a session (when no `AttendanceRecord` rows exist yet) must include every active roster student; otherwise `409 Attendance.RosterIncomplete` is returned listing the missing student IDs. Subsequent `PUT`s may submit any subset (upsert). Duplicate student IDs are rejected (`400` on `entries[i].studentId`). Maximum 500 entries per request.
5. **Uniqueness & notes**: One non-deleted `AttendanceRecord` per `(SessionId, StudentId)` enforced by a unique filtered index (`[IsDeleted] = 0`) and `RowVersion` optimistic concurrency (`409 Attendance.ConcurrentUpdate`). Status values: `Present`, `Absent`, `Late`, `Excused`. Notes are optional, stored raw (no HTML encoding), max 500 characters, and never exposed to students.
6. **Instructor edit window**: Instructors may create or edit records until `referenceTime + Attendance:InstructorEditWindowDays`, where `referenceTime = EndsAt` (or `StartsAt` if `EndsAt` is null). Expired edits return `409 Attendance.EditWindowClosed`. Setting `InstructorEditWindowDays = 0` makes the window unlimited. Holders of `attendance.override` bypass the window.
7. **Attendance percentage**: `Round2((Present + Late) / (Present + Late + Absent) * 100)`. `Excused` is excluded from both numerator and denominator. A denominator of `0` yields `null`.
8. **Grid & summary scope**: Include distinct students with `EnrollmentStatus` in `{Active, Suspended, Completed}` (excluding `Cancelled`, while keeping their historical records). Soft-deleted and `Recorded` sessions are excluded. Deleting a session that has attendance records is blocked by `SessionHasAttendanceGuard` (`409 Session.HasAttendance`).

---

## 2. Endpoints

| Method | Route | Auth / Permission | Purpose |
|---|---|---|---|
| `GET` | `/api/v1/instructor/sessions/{sessionId:guid}/attendance` | `attendance.mark` + cohort ownership (`cohorts.access.any` bypass) | Load trackable session roster (`Active` enrollments `LEFT JOIN` records), `isTaken`, `canMark`, `windowClosesAt` |
| `PUT` | `/api/v1/instructor/sessions/{sessionId:guid}/attendance` | `attendance.mark` + cohort ownership | Bulk mark/upsert attendance in a single transaction; returns counts + `created`/`updated`/`unchanged` |
| `PATCH` | `/api/v1/instructor/attendance/{id:guid}` | `attendance.mark` + cohort ownership | Update an individual record's `status` and/or `notes` within the edit window (empty string clears `notes`, omitted leaves unchanged) |
| `PATCH` | `/api/v1/admin/attendance/{id:guid}` | `attendance.override` | Admin override for any cohort/record with no ownership or edit-window restriction |
| `GET` | `/api/v1/admin/cohorts/{cohortId:guid}/attendance` | `attendance.read` | Paginated attendance grid (`page`, `pageSize`, `from`, `to` on `StartsAt`); max 200 sessions per range (`409 Attendance.TooManySessions`) |
| `GET` | `/api/v1/admin/cohorts/{cohortId:guid}/attendance/summary` | `attendance.read` | Per-student and combined cohort attendance summary (`from`, `to`, `page`, `pageSize`, `sort=name\|percentage` with `null` last) |
| `GET` | `/api/v1/me/cohorts/{cohortId:guid}/attendance` | `[Authorize]` + `IEnrollmentAccessService` | Caller's own trackable session records and summary (`from`, `to`); omits `notes` and `markedBy` |

---

## 3. Permissions

| Permission | SuperAdmin / Admin | Instructor | Student |
|---|:---:|:---:|:---:|
| `attendance.mark` | Granted | Granted | — |
| `attendance.read` | Granted | — | — |
| `attendance.override` | Granted | — | — |

- Built-in role grants are inserted by `DbSeeder` **only** when a permission row is first created (re-seeding never restores manually revoked grants).
- Instructor endpoints also enforce `IInstructorOwnershipService.EnsureCanManageCohortAsync` (`403 Access.NotCohortInstructor`); holders of `cohorts.access.any` bypass ownership.
- The student endpoint enforces `IEnrollmentAccessService.CheckAsync` (`Access.NotEnrolled`, `Access.NotActive`, `Access.PaymentOverdue`; payment blocking follows `EnforcePaymentBlock`, OFF by default).

---

## 4. Configuration

```json
{
  "Attendance": {
    "InstructorEditWindowDays": 7
  }
}
```

- Bound to `AttendanceOptions` (`SectionName = "Attendance"`) with `ValidateOnStart()`.
- Must be `>= 0`. Default is `7` days after `Session.EndsAt` (`0` disables the window limit).

---

## 5. Percentage Formula & Worked Example

$$\text{Percentage} = \text{Round2}\!\left(\frac{\text{Present} + \text{Late}}{\text{Present} + \text{Late} + \text{Absent}} \times 100\right)$$

- `Excused` is excluded from numerator and denominator.
- If `Present + Late + Absent == 0`, `Percentage` is `null`.
- Rounding uses `MoneyMath.Round2` (`MidpointRounding.AwayFromZero`).

**Worked example (3 students, 4 trackable sessions):**

| Student | Records | P | L | A | E | Numerator (`P+L`) | Denominator (`P+L+A`) | Percentage |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| S1 | P, P, L, A | 2 | 1 | 1 | 0 | 3 | 4 | **75.00%** |
| S2 | P, E, E, A | 1 | 0 | 1 | 2 | 1 | 2 | **50.00%** |
| S3 | E | 0 | 0 | 0 | 1 | 0 | 0 | **null** |
| **Cohort (`Combine`)** | — | **3** | **1** | **2** | **3** | **4** | **6** | **66.67%** |

---

## 6. Reuse in M10 (Admin Dashboard & Reports)

M10's `GET /api/v1/admin/reports/attendance?cohortId=` can reuse M7's domain and query building blocks directly without loading row-level `AttendanceRecord` entities:

1. **SQL grouped-counts query**: Group `AttendanceRecords` joined to non-deleted trackable `Sessions` (`Type` in `{Live, InPerson}`) filtered by `CohortId` and `[from, to]` on `StartsAt`, grouping by `(CohortId, Status)` or `(StudentId, Status)` and projecting `Count = g.Count()` (same pattern as `AttendanceSummaryQueryService`). Exclude `Cancelled` enrollments when computing cohort rates.
2. **Domain aggregation**: Map the grouped counts into `AttendanceCounts`, merge across students or cohorts with `AttendanceCounts.Combine(...)`, and compute the exact rounded rate with `AttendanceCalculator.Summarize(...)`.

---

## 7. Deviations from Roadmap & Domain Model

- **`docs/03-domain-model.md` naming**: `AttendanceRecord` uses `StudentId` (matching `Enrollment.StudentId` and `Submission.StudentId`) instead of `StudentUserId`, and `MarkedBy`/`UpdatedBy` are `string` user identifiers (consistent with `IAuditable` across M3–M6) rather than `Guid` FKs.
- **Additional instructor roster endpoint**: Added `GET /api/v1/instructor/sessions/{sessionId:guid}/attendance` (M7-T3) to support the instructor attendance-taking UI (`isTaken`, `canMark`, `windowClosesAt`), in addition to the roadmap's `PUT` and `PATCH` instructor endpoints.
- **Session deletion protection**: Added `SessionHasAttendanceGuard` (`IDeletionGuard<Session>` → `409 Session.HasAttendance`) so sessions with attendance cannot be soft-deleted.

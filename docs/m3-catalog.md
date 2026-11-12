# Milestone 3 — Catalog Architecture & API Reference

Milestone 3 establishes the complete course catalog domain, encompassing Instructors, Courses, Cohorts, Sessions, and Recordings, along with bilingual public browsing and administrative management.

---

## 1. Domain Entities & Database Schema

```
+--------------------+       1..*       +--------------------+
|     Instructor     |<-----------------|  CourseInstructor  |
+--------------------+                  +--------------------+
| Id (PK)            |                            |
| UserId (FK, null)  |                            | *..1
| ThumbnailKey       |                  +--------------------+       1..*       +--------------------+
| DisplayOrder       |                  |       Course       |<-----------------|       Cohort       |
| IsActive           |                  +--------------------+                  +--------------------+
| IsDeleted          |                  | Id (PK)            |                  | Id (PK)            |
+--------------------+                  | Slug (Unique)      |                  | CourseId (FK)      |
                                        | ThumbnailKey       |                  | Code               |
                                        | DisplayOrder       |                  | StartDate, EndDate |
                                        | IsPublished        |                  | Capacity           |
                                        | IsDeleted          |                  | EnrolledCount      |
                                        +--------------------+                  | Status             |
                                                                                +--------------------+
                                                                                          | 1..*
                                                                                +--------------------+
                                                                                |      Session       |
                                                                                +--------------------+
                                                                                | Id (PK)            |
                                                                                | CohortId (FK)      |
                                                                                | Title, Description |
                                                                                | Type (Live/InPerson|
                                                                                |       /Recorded)   |
                                                                                | StartsAt, EndsAt   |
                                                                                | MeetingLink, Room  |
                                                                                | DisplayOrder       |
                                                                                +--------------------+
                                                                                          | 1..*
                                                                                +--------------------+
                                                                                |     Recording      |
                                                                                +--------------------+
                                                                                | Id (PK)            |
                                                                                | SessionId (FK)     |
                                                                                | Url / StorageKey   |
                                                                                | DurationSeconds    |
                                                                                +--------------------+
```

- **Bilingual Content**: User-facing titles, descriptions, bios, and outlines use translation tables (`CourseTranslation`, `InstructorTranslation`) with required Arabic (`ar`) and optional English (`en`). English falls back gracefully to Arabic when missing.
- **Soft Delete**: All main entities implement `ISoftDeletable` (`IsDeleted`, `DeletedAt`) with global query filters.
- **Audit Logging**: Entities implement `IAuditable` (`CreatedAt`, `CreatedBy`, `UpdatedAt`, `UpdatedBy`).

---

## 2. API Reference

All administrative endpoints require authentication (`Bearer <JWT>`) and specific permissions. Public endpoints allow anonymous access and honor language resolution (`?lang=ar|en` or `Accept-Language` header).

### 2.1 Instructors

| Method | Endpoint | Permission | Description |
|---|---|---|---|
| `GET` | `/api/v1/admin/instructors` | `instructors.read` | Paginated admin list (filters: `isActive`, `page`, `pageSize`) |
| `GET` | `/api/v1/admin/instructors/{id:guid}` | `instructors.read` | Admin instructor details |
| `POST` | `/api/v1/admin/instructors` | `instructors.write` | Create instructor with localized content |
| `PUT` | `/api/v1/admin/instructors/{id:guid}` | `instructors.write` | Update instructor profile and translations |
| `DELETE` | `/api/v1/admin/instructors/{id:guid}` | `instructors.delete` | Soft delete instructor (guarded against active course assignments) |
| `PUT` | `/api/v1/admin/instructors/reorder` | `instructors.write` | Atomically reorder global instructor display order |
| `POST` | `/api/v1/admin/instructors/{id:guid}/photo` | `instructors.write` | Upload instructor avatar image (JPG, PNG, WebP) |
| `DELETE` | `/api/v1/admin/instructors/{id:guid}/photo` | `instructors.write` | Remove instructor avatar image |
| `GET` | `/api/v1/instructors` | Anonymous | Public paginated instructor directory (localized) |

### 2.2 Courses

| Method | Endpoint | Permission | Description |
|---|---|---|---|
| `GET` | `/api/v1/admin/courses` | `courses.read` | Paginated admin list (filters: `isPublished`, `page`, `pageSize`) |
| `GET` | `/api/v1/admin/courses/{id:guid}` | `courses.read` | Admin course details |
| `POST` | `/api/v1/admin/courses` | `courses.write` | Create course with unique slug and localized content |
| `PUT` | `/api/v1/admin/courses/{id:guid}` | `courses.write` | Update course details, slug, and translations |
| `DELETE` | `/api/v1/admin/courses/{id:guid}` | `courses.delete` | Soft delete course (guarded against active cohorts) |
| `PUT` | `/api/v1/admin/courses/reorder` | `courses.write` | Atomically reorder global course display order |
| `POST` | `/api/v1/admin/courses/{id:guid}/thumbnail` | `courses.write` | Upload course thumbnail image (JPG, PNG, WebP) |
| `DELETE` | `/api/v1/admin/courses/{id:guid}/thumbnail` | `courses.write` | Remove course thumbnail image |
| `GET` | `/api/v1/admin/courses/{id:guid}/instructors` | `courses.read` | Get ordered instructor assignments for a course |
| `PUT` | `/api/v1/admin/courses/{id:guid}/instructors` | `courses.write` | Atomically assign ordered instructor list to course |
| `GET` | `/api/v1/courses` | Anonymous | Public paginated course catalog (filters: `q`, `instructorId`, `slug`) |
| `GET` | `/api/v1/courses/{id:guid}` | Anonymous | Public course details with active assigned instructors |

### 2.3 Cohorts

| Method | Endpoint | Permission | Description |
|---|---|---|---|
| `GET` | `/api/v1/admin/cohorts` | `cohorts.read` | Paginated admin list (filters: `courseId`, `status`, `page`, `pageSize`) |
| `GET` | `/api/v1/admin/cohorts/{id:guid}` | `cohorts.read` | Admin cohort details (includes calculated `AvailableSeats`) |
| `POST` | `/api/v1/admin/cohorts` | `cohorts.write` | Create cohort (validates `EndDate > StartDate`, `Capacity >= 1`) |
| `PUT` | `/api/v1/admin/cohorts/{id:guid}` | `cohorts.write` | Update cohort (validates `Capacity >= EnrolledCount`) |
| `DELETE` | `/api/v1/admin/cohorts/{id:guid}` | `cohorts.delete` | Soft delete cohort (guarded against `EnrolledCount > 0` and sessions) |

### 2.4 Sessions

| Method | Endpoint | Permission | Description |
|---|---|---|---|
| `GET` | `/api/v1/admin/cohorts/{cohortId:guid}/sessions` | `sessions.read` | List cohort sessions ordered by `DisplayOrder` |
| `POST` | `/api/v1/admin/cohorts/{cohortId:guid}/sessions` | `sessions.write` | Create session (Live requires MeetingLink; InPerson requires Room; within cohort dates) |
| `GET` | `/api/v1/admin/sessions/{id:guid}` | `sessions.read` | Admin session details |
| `PUT` | `/api/v1/admin/sessions/{id:guid}` | `sessions.write` | Update session details and schedule |
| `DELETE` | `/api/v1/admin/sessions/{id:guid}` | `sessions.delete` | Soft delete session (guarded against existing recordings) |
| `PUT` | `/api/v1/admin/cohorts/{cohortId:guid}/sessions/reorder` | `sessions.write` | Scoped reorder of sessions within a cohort |

### 2.5 Recordings

| Method | Endpoint | Permission | Description |
|---|---|---|---|
| `GET` | `/api/v1/admin/sessions/{sessionId:guid}/recordings` | `sessions.read` | List recordings for a session |
| `POST` | `/api/v1/admin/sessions/{sessionId:guid}/recordings` | `sessions.write` | Add recording (exclusive `Url` or `StorageKey`, HTTPS, no traversal) |
| `GET` | `/api/v1/admin/recordings/{id:guid}` | `sessions.read` | Get recording by ID |
| `PUT` | `/api/v1/admin/recordings/{id:guid}` | `sessions.write` | Update recording source and duration |
| `DELETE` | `/api/v1/admin/recordings/{id:guid}` | `sessions.delete` | Soft delete recording |

---

## 3. Core Architecture Patterns

### 3.1 Deletion Guards (`IDeletionGuard<TEntity>`)
Cascading hard deletes in relational databases often lead to accidental data loss. We enforce business-level referential integrity using deletion guards that return `409 Conflict` before any soft delete operation proceeds:
- `InstructorAssignedToCoursesGuard`: Blocks deleting an instructor assigned to any courses (`Instructor.HasCourses`).
- `CourseHasCohortsGuard`: Blocks deleting a course with existing cohorts (`Course.HasCohorts`).
- `CohortHasEnrollmentsGuard`: Blocks deleting a cohort with enrolled students (`Cohort.HasEnrollments`).
- `CohortHasSessionsGuard`: Blocks deleting a cohort with existing sessions (`Cohort.HasSessions`).
- `SessionHasRecordingsGuard`: Blocks deleting a session that has recordings (`Session.HasRecordings`).

### 3.2 Display Order Reordering (`IDisplayOrderReorderer`)
The reorder service provides transactional resequencing of entities implementing `IHasDisplayOrder`:
- **Validation**: Enforces exact-set verification: input IDs must exactly match existing entity IDs in the scope (no missing, duplicate, or foreign IDs).
- **Sequencing**: Updates items in a single transaction with compact 1-based sequential ordering (`1, 2, 3...`).
- **Next Order**: Automatically appends new records at `Max(DisplayOrder) + 1`.

### 3.3 Entity Image Upload (`IEntityImageUploadService`)
Centralized image pipeline for avatars and course thumbnails:
- **Security**: Sniffs magic bytes to allow only genuine PNG, JPEG, and WebP images. Blocks SVGs, HTML, and executables.
- **Constraints**: Enforces a 5 MB upload limit.
- **Storage**: Integrates with `IFileStorage` under `public/{folder}/` paths. Automatically cleans up superseded files upon updates or deletions.

### 3.4 Atomic Seat Reservation (`ICohortSeatService`)
Prevents race conditions and overselling during concurrent enrollment:
- **Atomic Reservation**: Uses EF Core `ExecuteUpdateAsync` with conditional predicate:
  ```sql
  UPDATE Cohorts
  SET EnrolledCount = EnrolledCount + 1
  WHERE Id = @id AND Status = 1 AND EnrolledCount < Capacity
  ```
- **Concurrency**: Lock-free, transactional, and operates without tracking entity state in memory.
- **Release**: Safely decrements seats:
  ```sql
  UPDATE Cohorts
  SET EnrolledCount = EnrolledCount - 1
  WHERE Id = @id AND EnrolledCount > 0
  ```

---

## 4. Milestone 5 (Enrollment) Integration Notice

> [!IMPORTANT]
> **To the M5 Enrollment Feature Developer:**
>
> 1. `ICohortSeatService.ReserveSeatAsync(cohortId, cancellationToken)` and `ReleaseSeatAsync(cohortId, cancellationToken)` **DO NOT** create their own database transactions and **DO NOT** call `SaveChangesAsync`.
> 2. You **MUST** invoke `ICohortSeatService.ReserveSeatAsync` **inside the outer enrollment transaction** (`IDbContextTransaction`).
> 3. If enrollment fails (e.g., student balance check fails, cash payment creation fails, or validation errors occur), simply rolling back the outer transaction will automatically revert the reserved seat without requiring manual compensation logic.
> 4. If `ReserveSeatAsync` returns failure, inspect `result.Error.Code`:
>    - `Cohort.NotFound`: The specified cohort does not exist.
>    - `Cohort.NotOpen`: The cohort is in `Draft`, `Closed`, or `Completed` status.
>    - `Cohort.AtCapacity`: All seats have been filled (`EnrolledCount >= Capacity`). Return an HTTP 409 or business conflict to the student.


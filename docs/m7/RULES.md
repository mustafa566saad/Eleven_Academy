# M7 Rules (read once per task)
Also read docs/m6/RULES.md (and the older rules files it points to): follow their ONE-WAY WORKFLOW and CONVENTIONS exactly. M7 changes:
- Commit `feat(m7-tN): <title>`; handoff file is docs/m7/CONTEXT.md.
- Namespace for auto-registration: Eleven.Infrastructure.Catalog.Attendance. Pure domain rules live in Eleven.Domain/Attendance (no EF, DI, IO, clock, DB). Time always comes from IDateTimeProvider.
- NEW permissions (created in T2): attendance.mark (Instructor, Admin), attendance.read (Admin), attendance.override (Admin). New permissions are granted to built-in roles ONLY when the permission row is first created (same rule as M6-T2).
- AUTHORIZATION: instructor endpoints need the permission AND IInstructorOwnershipService (403 `Access.NotCohortInstructor`; holders of cohorts.access.any bypass). The student endpoint is [Authorize] only plus IEnrollmentAccessService not denied (403 with its code), and returns only the caller's own data.
- Business rule failures return 409 with the codes named in the cards. Notes are stored raw (no HTML processing), max 500 chars, and are never shown to students.
- DEFAULT BUSINESS RULES (if docs/03-domain-model.md defines otherwise, follow the docs and list the differences in your final reply):
 1. Trackable session = type Live or InPerson with a StartsAt. Recorded sessions are not trackable (`Attendance.SessionNotTrackable`).
 2. Marking is allowed only once the session has started (now >= StartsAt), else `Attendance.SessionNotStarted`.
 3. Roster = students with an Active enrollment in the session's cohort when marking. Other students cannot be marked (`Attendance.StudentNotEnrolled`).
 4. The FIRST bulk PUT for a session must include every roster student (`Attendance.RosterIncomplete`, listing the missing students). Later PUTs may send any subset (upsert). Duplicate student ids are rejected.
 5. One record per (session, student). Status: Present | Absent | Late | Excused. Notes optional.
 6. Instructors can create or edit until reference time + Attendance:InstructorEditWindowDays (default 7; 0 = unlimited), where reference time = session EndsAt, else StartsAt (`Attendance.EditWindowClosed`). Holders of attendance.override skip the window.
 7. Percentage = (Present + Late) / (Present + Late + Absent) * 100, Round2. Excused is excluded from numerator and denominator. Denominator 0 gives null. It is computed over the student's own records (inside the optional from/to range).
 8. Grid and summary include students whose enrollment in the cohort is Active, Suspended or Completed (Cancelled students are excluded; their records are kept). Soft-deleted and non-trackable sessions are excluded.

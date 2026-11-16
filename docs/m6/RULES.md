# M6 Rules (read once per task)
Also read docs/m5/RULES.md (and the older rules files it points to): follow their ONE-WAY WORKFLOW and CONVENTIONS exactly. M6 changes:
- Commit `feat(m6-tN): <title>`; handoff file is docs/m6/CONTEXT.md.
- Namespaces for auto-registration: Eleven.Infrastructure.Catalog.Materials, .Assignments, .Submissions. Pure domain rules live in Eleven.Domain/Assignments (no EF, DI, IO, clock, DB).
- NEW permissions (created in T2): materials.manage, assignments.manage, submissions.grade, cohorts.access.any (bypasses instructor ownership; Admin only). Student endpoints use [Authorize] only.
- AUTHORIZATION LAYERS: (1) the permission policy; (2) cohort scope: an instructor must pass IInstructorOwnershipService, else 403 `Access.NotCohortInstructor` (holders of cohorts.access.any bypass); a student must get Allowed from IEnrollmentAccessService.CheckAsync, else 403 with its code (`Access.NotEnrolled`, `Access.NotActive`, `Access.PaymentOverdue`). A student's own resource addressed by id (a submission) that belongs to someone else returns 404.
- FILES: every M6 file is private (keys under private/materials, private/assignments, private/submissions). All uploads go through IUploadService (T4). Never use client file names for storage; stored original names are sanitized (no path chars or CR/LF, max 200). Never parse a key for authorization: look up the exact FileKey in the DB.
- UPLOAD ORDER: save the file BEFORE its DB row; if the DB write fails, delete the saved files. After a successful DB delete, delete stored files best-effort (log failures, never fail the request).
- Student text is stored raw (no HTML processing) with max lengths; no PII in logs.
- DEFAULT BUSINESS RULES (if docs/03-domain-model.md defines otherwise, follow the docs and list the differences in your final reply):
 1. Materials and assignments belong to a Cohort (materials may also link to a Session only if the docs say so).
 2. An instructor of a cohort = the user linked to an Instructor who is assigned to the cohort's course (or the cohort's own instructor if the schema has that field).
 3. One submission per student per assignment; no resubmission.
 4. On time = SubmittedAt <= DueDate (inclusive). Late policy: Reject | Accept | AcceptWithPenalty. Penalty% = min(PenaltyPercentPerDay * daysLate, MaxPenaltyPercent) with daysLate = ceil((SubmittedAt - DueDate) / 24h), at least 1. FinalScore = Round2(Score * (1 - penalty/100)).
 5. Grading: 0 <= Score <= MaxScore, at most 2 decimals, feedback max 4000 chars; re-grading overwrites; GradedAt and GradedBy recorded.
 6. A student sees Score, FinalScore and Feedback only after grading.
 7. Upload limits come from config (Uploads:* per category). Executables, html, svg and scripts are never allowed.

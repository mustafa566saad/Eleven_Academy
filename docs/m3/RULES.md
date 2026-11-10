# M3 Rules (read once per task)

## ONE-WAY WORKFLOW
1. Read this file and docs/m3/CONTEXT.md. Then open ONLY the files in the task's READ ONLY list. No directory listings, no repo-wide grep, no exploring.
2. Plan in at most 10 lines. Do not re-plan later.
3. Write all new files in as few tool calls as possible, each file ONCE. Never re-open or re-verify a file you just wrote.
4. Edit existing files ONLY if the task lists them under EDIT. Everything else is add-only. Never edit files created by earlier tasks.
5. Build ONCE: `dotnet build -nologo -v q`. On errors, open only the files named in the errors, fix, rebuild.
6. Migrations only when the task says so: one `dotnet ef migrations add`, never hand-edit generated files.
7. Tests: run only the new classes (`dotnet test --filter "FullyQualifiedName~<Class>"`), fix only failures. Run the full suite ONCE at the end.
8. Finish: append max 6 lines to the "Done log" in docs/m3/CONTEXT.md (task, new paths worth reusing, new interfaces/helpers, deviations). Commit `feat(m3-tN): <title>`. Reply with max 10 lines. STOP.
9. If an earlier task's code blocks you, STOP and tell me. Do not change it.

## CONVENTIONS
- Follow docs/03-domain-model.md field names and the M0-M2/hardening conventions (Result<T>, ValidationError, ErrorCodes, FluentValidation, Mapperly, ProblemDetails, same layout as the Instructor feature).
- Services: interface in Application, implementation in Eleven.Infrastructure/Catalog/ (auto-registered after T2). Controllers need no registration.
- Admin permissions: instructors.*, courses.*, cohorts.*, sessions.* (read=GET, write=POST/PUT/PATCH/reorder/upload, delete=DELETE). Public endpoints anonymous. Class-level [Authorize] on admin controllers. Route constraints `{id:guid}`.
- Translations: ar required, en optional, fallback ar; load only the requested language + ar.
- Reads: AsNoTracking + projection, no N+1, paginated lists (max 100), CancellationToken everywhere, no DateTimeOffset.UtcNow (use IDateTimeProvider).
- Deleting a parent with active children = business error 409, via IDeletionGuard<T>. Never cascade.
- Images: jpg/png/webp only, no SVG, under public/<folder>.
- Unique indexes on soft-deletable entities filtered by IsDeleted = 0.

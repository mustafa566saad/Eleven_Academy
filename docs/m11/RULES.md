# M11 Rules (read once per task)
Also read `docs/m10/RULES.md` (and the older rules files it chains to: `docs/m9/RULES.md`, `docs/m8/RULES.md`, `docs/m7/RULES.md`, `docs/m6/RULES.md`, `docs/m5/RULES.md`, `docs/m4/RULES.md`, `docs/m3/RULES.md`).

## ONE-WAY WORKFLOW
1. Read `docs/m11/RULES.md`, `docs/m11/CONTEXT.md`, and ONLY the files in the task's READ ONLY list. No directory listings, no repo-wide grep, no exploring.
2. Plan in at most 10 lines. Do not re-plan later.
3. Write each new file ONCE in as few tool calls as possible. Never re-open or re-verify a file you just wrote.
4. Edit existing files ONLY if the task lists them under EDIT. Everything else is add-only. Never edit files created by earlier tasks.
5. Build ONCE: `dotnet build -nologo -v q` (must succeed with 0 warnings). On errors, open only the files named in the errors, fix, rebuild.
6. Tests: run only the new test classes per task (`dotnet test --filter "FullyQualifiedName~<Class>" --no-build --nologo`), fix only failures. Run the full `dotnet test` suite ONCE in T8.
7. Finish: append max 6 lines to `## Done Log` in `docs/m11/CONTEXT.md` (task, new paths worth reusing, new interfaces/helpers, deviations). Commit `feat(m11-tK): <title>`. Reply in max 10 lines.
8. STOP if blocked by an earlier task's code; report the block and do not alter earlier code outside EDIT.

## M11 AUTHORITATIVE RULES
a) **`AuditLog`**:
   - `Id` (`long` identity PK), `EntityName` (max 100), `EntityId` (max 100), `Action` (`Created`, `Updated`, `Deleted`), `OldValues` (`nvarchar(max)`, JSON nullable), `NewValues` (`nvarchar(max)`, JSON nullable), `ChangedBy` (`string?`, max 100 matching `IAuditable.CreatedBy`), `OccurredAt` (`DateTimeOffset`), `IpAddress` (`string?`, max 64).
   - Never soft-deleted (`ISoftDeletable` not implemented), never audited recursively.
b) **`AuditSaveChangesInterceptor`**:
   - Populates `IAuditable` (`CreatedAt`/`CreatedBy` on `Added`; `UpdatedAt`/`UpdatedBy` on `Modified`) for all `IAuditable` entities when not already set.
   - Writes `AuditLog` entries for all state changes (`Added`, `Modified`, `Deleted` — treating `IsDeleted` flip `false -> true` as `Deleted`) on business entities (excluding `AuditLog`, `RefreshToken`, and Identity token/claim noise tables).
   - Captures `AuditLog` whenever an authenticated user (`ICurrentUserService.UserId != null`) initiates the write (and skips anonymous/background seeding unless explicitly enabled, preventing seed noise).
   - MUST redact sensitive properties (`PasswordHash`, `SecurityStamp`, `ConcurrencyStamp`, `TokenHash`, `RowVersion`, anything containing `Password`, `Secret`, `Token`) before serializing `OldValues`/`NewValues`.
c) **Permission**: `audit.read` (`Permissions.AuditRead`) granted to `Admin` and `SuperAdmin` ONLY when the permission row is first created.
d) **Security & Production rules**:
   - NEVER write, echo, or commit real secrets.
   - Demo seeding (`SeedDataService`) MUST read any demo password from configuration (`Seeding:DemoUserPassword`), be OFF by default (`Seeding:DemoDataEnabled = false`), and be 100% idempotent.
   - `Database:AutoMigrate` must default safely (`false` in Production).
e) **Build**: Must remain 0 warnings even after enabling XML documentation for Swagger.

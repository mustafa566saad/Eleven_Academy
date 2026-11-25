# M11 – Hardening, Audit Log & Production Readiness

This document describes the Audit Logging, Security & Architecture Hardening, Performance Audit, OpenAPI Polish, and Demo Seeding delivered in Milestone 11 (`M11-T0` through `M11-T8`).

---

## 1. Audit Logging (`AuditLog` & `AuditSaveChangesInterceptor`)

1. **`AuditLog` Entity (`AuditLogs` table, migration `AddAuditLogs`)**:
   - Columns: `Id` (`bigint` identity PK), `EntityName` (`nvarchar(100)`), `EntityId` (`nvarchar(100)`), `Action` (`Created` | `Updated` | `Deleted`, stored as string max 20), `OldValues` (`nvarchar(max)`, nullable JSON), `NewValues` (`nvarchar(max)`, nullable JSON), `ChangedBy` (`nvarchar(100)`, authenticated user ID), `OccurredAt` (`datetimeoffset`), `IpAddress` (`nvarchar(64)`).
   - Indexes: `(OccurredAt)`, `(EntityName, EntityId)`, `(ChangedBy, OccurredAt)`.
   - Never soft-deleted and never audited recursively.
2. **`AuditSaveChangesInterceptor` (`SaveChangesInterceptor`)**:
   - Populates `IAuditable` (`CreatedAt`/`CreatedBy` on `Added`; `UpdatedAt`/`UpdatedBy` on `Modified`) using `IDateTimeProvider` and `ICurrentUserService.UserId`.
   - Records `AuditLog` entries in the **same `SaveChanges` unit of work** whenever `ICurrentUserService.UserId != null` (skips anonymous startup seeding/background jobs to avoid seed noise; rolls back atomically if the transaction fails).
   - Treats `ISoftDeletable.IsDeleted` flipping `false -> true` as `AuditAction.Deleted`.
   - Excludes `AuditLog`, `RefreshToken`, and Identity token/claim tables (`IdentityUserToken<>`, `IdentityUserLogin<>`, `IdentityUserClaim<>`, `IdentityRoleClaim<>`).
3. **Sensitive-Data Redaction (`AuditPayloadBuilder`)**:
   - Omits concurrency/noise properties (`RowVersion`, `ConcurrencyStamp`, `SecurityStamp`); noise-only updates produce no `AuditLog` row.
   - Redacts sensitive properties (`PasswordHash`, `NormalizedPassword`, and any property containing `Password`, `Secret`, `Token`, `ApiKey`, `PrivateKey`) to `"[REDACTED]"`.
   - Truncates strings exceeding 2,000 characters to 2,000 chars + `"..."`.
4. **Admin Query Endpoint**:
   - `GET /api/v1/admin/audit-logs?entityName=&entityId=&action=&changedBy=&from=&to=&page=1&pageSize=20`
   - Requires `[Authorize]` + `[HasPermission(Permissions.AuditRead)]` (`audit.read`, granted to `Admin` and `SuperAdmin` on first seed).
   - Ordered newest-first (`OccurredAt desc`, `Id desc`), `AsNoTracking()`, paginated (`pageSize` max 100).

---

## 2. OWASP Top 10 & Soft-Delete Automated Audit (`M11SecurityAndArchitectureTests`)

- **A01 Broken Access Control**: Reflection audit verifies every `/api/v1/admin/*` and `/api/v1/instructor/*` controller/action enforces `[Authorize]` + `[HasPermission(...)]`, and every `/api/v1/me/*` controller enforces `[Authorize]`.
- **Soft-Delete Integrity**: EF Core model audit verifies 100% of `ISoftDeletable` entities have a global query filter (`!IsDeleted`).
- **A03 SQL Injection**: Source scan verifies zero `FromSqlRaw`/`ExecuteSqlRaw` calls using string interpolation or concatenation.
- **A02/A07 Secrets**: Config scan verifies zero hardcoded `Jwt:Key`, `SuperAdmin:Password`, or `SA_PASSWORD` literals in `appsettings.json` or `docker-compose.yml`.
- **Security Headers & ProblemDetails**: Added `X-Content-Type-Options: nosniff` to `SecurityHeadersMiddleware` alongside `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`, and `Permissions-Policy`; verified RFC 7807 `ProblemDetails` responses never leak stack traces.
- **IDOR Isolation**: Verified Student B cannot access Student A's notifications, enrollment installments, or evaluations.
- **Container & Startup Hardening**: Guarded startup migration/seeding in `Program.cs` behind `Database:AutoMigrate` (defaults to `false` in Production) and installed `tzdata` in `Dockerfile` runtime stage so `Africa/Cairo` resolves reliably in Linux containers.

---

## 3. Performance Audit (`IndexAndQueryAuditTests`)

- **Foreign Key Index Audit**: Programmatically verified 100% of foreign keys across all domain entities in `ElevenDbContext` have a covering index or primary key (0 missing).
- **Critical Filter Columns Audit**: Verified indexes exist on `Enrollments.(Status)`, `Enrollments.(CohortId)`, `Installments.(Status, DueDate)`, `Payments.(ReceivedAt)`, `Evaluations.(StudentId, IsVisible, EvaluationDate)`, `Notifications.(UserId, IsRead, CreatedAt)`, and `AuditLogs.(OccurredAt)`.
- **N+1 Regression Check (`DbCommandInterceptor`)**: Verified constant O(1) SQL query counts (1 vs 5 rows) on `GET /api/v1/courses`, `GET /api/v1/admin/enrollments`, `GET /api/v1/me/notifications`, and `GET /api/v1/admin/audit-logs`.

---

## 4. OpenAPI / Swagger Polish & Demo Seeding

- **OpenAPI / Swagger (`SwaggerConfiguration.cs`, `SwaggerOpenApiTests`)**:
  - XML documentation enabled (`GenerateDocumentationFile=true` with `<NoWarn>1591</NoWarn>` for 0-warning builds), `OpenApiInfo` (`Eleven Academy API`, `v1`), `Bearer` JWT security scheme/requirement, and `CustomSchemaIds` (`FullName` with `+` -> `.`).
  - Enabled in Development only by default (disabled in Production).
- **Idempotent Demo Seeding (`ISeedDataService` / `SeedDataService`, `SeedDataServiceTests`)**:
  - Gated by `Seeding:DemoDataEnabled` (default `false` in `appsettings.json`).
  - Requires `Seeding:DemoUserPassword` via user-secrets/env vars (throws `InvalidOperationException` if empty; never hardcodes passwords).
  - Idempotently seeds 1 instructor user + bilingual profile, 1 published bilingual course (`demo-dotnet-backend`), 1 monthly pricing plan (3x 1000 EGP), 1 open cohort (`DEMO-2026-A`) + 2 sessions, and 2 enrolled students with installments.

---

## 5. Production Deployment Checklist

- [ ] Rotate any development secrets before production deployment; store all production secrets in a secret manager or environment variables (never in `appsettings.json` or git).
- [ ] Enforce HTTPS/TLS termination at the reverse proxy and configure `Forwarded:KnownProxies` / `Forwarded:KnownNetworks` for accurate client IP & rate limiting.
- [ ] Set `Database:AutoMigrate=false` in Production and apply EF Core migrations via explicit CI/CD migration scripts (`dotnet ef migrations script --idempotent`).
- [ ] Keep `Seeding:DemoDataEnabled=false` in Production.
- [ ] Configure `Cors:AllowedOrigins` to exact production frontend origins (no `*` wildcards).
- [ ] Configure `Smtp:*` (`Enabled=true`, `Host`, `Port`, `UseSsl`, credentials, `FromAddress`) for email delivery.
- [ ] Verify `/health` liveness and database readiness probes in your orchestrator.

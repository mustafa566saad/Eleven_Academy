# M11 Context

## Facts (verified from repo)
| # | Question | Fact (path + signature) |
|---|---|---|
| F1 | `IAuditable` properties & `ElevenDbContext.SaveChangesAsync` | `IAuditable` (`src/Eleven.Domain/Common/IAuditable.cs`): `CreatedAt` (`DateTimeOffset`), `CreatedBy` (`string?`), `UpdatedAt` (`DateTimeOffset?`), `UpdatedBy` (`string?`). `ElevenDbContext.SaveChangesAsync` (`src/Eleven.Infrastructure/Persistence/ElevenDbContext.cs:80-107`) sets `CreatedAt`/`UpdatedAt` and soft-deletes `ISoftDeletable`, but does NOT set `CreatedBy`/`UpdatedBy` and has NO `SaveChangesInterceptor`. |
| F2 | `ICurrentUserService` & `IHttpContextAccessor` | `ICurrentUserService` (`src/Eleven.Application/Common/Interfaces/ICurrentUserService.cs`) exposes `Guid? UserId`, `string? Email`, `bool IsAuthenticated`, `IReadOnlyList<string> Roles`, `IReadOnlyList<string> Permissions`, `HasPermission(string)`. `AddHttpContextAccessor()` is registered in `src/Eleven.Api/Program.cs:30`, and `IHttpContextAccessor` is available in `Eleven.Infrastructure` for `RemoteIpAddress`. |
| F3 | Swagger registration & XML doc generation | Registered via `builder.Services.AddSwaggerDocumentation()` (`src/Eleven.Api/Program.cs:79`, `Eleven.Api.Configuration`). `src/Eleven.Api/Eleven.Api.csproj:24-25` already has `<GenerateDocumentationFile>true</GenerateDocumentationFile>` and `<NoWarn>$(NoWarn);1591</NoWarn>`. |
| F4 | `Program.cs` migration & `DbSeeder` startup logic | `src/Eleven.Api/Program.cs:253` calls `await DbSeeder.SeedAsync(app.Services);`; `DbSeeder.SeedAsync` (`src/Eleven.Infrastructure/Persistence/DbSeeder.cs:32-34`) unconditionally runs `dbContext.Database.MigrateAsync()` when `IsRelational()`. `Database:AutoMigrate` is NOT yet present. |
| F5 | `Dockerfile` `tzdata` for `Africa/Cairo` | NO — `Dockerfile` (`FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final`) does not install `tzdata`. |
| F6 | Root `README.md` status & sections | YES — `README.md` (81 lines) exists with sections: `Local Development Setup` (Prerequisites, Setting Secrets, Docker Compose, Running Tests, Environment Variables Reference) and `Core Architecture Patterns (M3+)`. |

## Domain API (filled by T1)
- `src/Eleven.Domain/Auditing/AuditAction.cs`: `AuditAction { Created = 0, Updated = 1, Deleted = 2 }`.
- `src/Eleven.Domain/Auditing/AuditPropertyChange.cs`: `AuditPropertyChange(string PropertyName, object? OldValue, object? NewValue)`, `AuditPayloadResult(string? OldValuesJson, string? NewValuesJson, bool HasChanges)`.
- `src/Eleven.Domain/Auditing/AuditPayloadBuilder.cs`: `IsSensitiveProperty(string propertyName)`, `Build(AuditAction action, IReadOnlyList<AuditPropertyChange> changes)` -> `AuditPayloadResult` (camelCase JSON, 2000-char truncation, noise omitted, secrets redacted).

## Audit & Schema Notes (filled by T2)
- `AuditLog` (`src/Eleven.Domain/Entities/AuditLog.cs`): `long Id` (identity PK), `EntityName` (100), `EntityId` (100), `AuditAction Action` (string 20), `OldValues`/`NewValues` (`nvarchar(max)`), `ChangedBy` (100), `OccurredAt`, `IpAddress` (64). Indexes: `(OccurredAt)`, `(EntityName, EntityId)`, `(ChangedBy, OccurredAt)`.
- `AuditSaveChangesInterceptor` (`src/Eleven.Infrastructure/Persistence/Interceptors/AuditSaveChangesInterceptor.cs`): registered Scoped in `DependencyInjection.cs` and attached to `ElevenDbContext`; populates `IAuditable` (`CreatedAt`/`CreatedBy`/`UpdatedAt`/`UpdatedBy`) and writes redacted `AuditLog` rows in the same UoW when `ICurrentUserService.UserId != null`.
- Added `Permissions.AuditRead = "audit.read"` to `Permissions.cs` (`Permissions.All`; `DbSeeder` grants to `Admin`/`SuperAdmin` on first creation).
- Generated EF migration `AddAuditLogs`.

## Security & Perf Findings (filled by T4/T5)
- T4 Security Audit (`M11SecurityAndArchitectureTests`, 6/6 passing):
  - A01 Access Control: All `/api/v1/admin/*` and `/api/v1/instructor/*` controllers/actions enforce `[Authorize]` + `[HasPermission]`; all `/api/v1/me/*` controllers enforce `[Authorize]`.
  - Soft-Delete Filters: 100% of `ISoftDeletable` entities have global EF Core query filters.
  - A03 SQL Injection & A02/A07 Secrets: 0 unsafe `FromSqlRaw`/`ExecuteSqlRaw` calls; 0 hardcoded secrets in `appsettings.json` or `docker-compose.yml`.
  - Gap Fixed (`SecurityHeadersMiddleware.cs`): Added missing `X-Content-Type-Options: nosniff` alongside `X-Frame-Options: DENY`; verified RFC 7807 ProblemDetails without stack traces and Student B vs A IDOR isolation.
  - Production Hardening: Added `Database:AutoMigrate` guard in `Program.cs` (defaults to `false` in Production) and installed `tzdata` in `Dockerfile` runtime stage for `Africa/Cairo`.
- T5 Performance Audit (`IndexAndQueryAuditTests`, 3/3 passing):
  - FK Index Audit: 100% of domain entity foreign keys in `ElevenDbContext` are covered by an index or PK (0 missing, no migration needed).
  - Critical Filter Columns Audit: All 7 high-traffic indexes verified (`Enrollments.(Status)`, `Enrollments.(CohortId)`, `Installments.(Status, DueDate)`, `Payments.(ReceivedAt)`, `Evaluations.(StudentId, IsVisible, EvaluationDate)`, `Notifications.(UserId, IsRead, CreatedAt)`, `AuditLogs.(OccurredAt)`).
  - N+1 Regression Check (`DbCommandInterceptor`): Constant SQL query counts verified (1 vs 5 rows) on `GET /api/v1/courses`, `GET /api/v1/admin/enrollments`, `GET /api/v1/me/notifications`, and `GET /api/v1/admin/audit-logs`.

## Done Log
- T1: Pure `AuditAction`, `AuditPropertyChange`, `AuditPayloadBuilder` (secret redaction, noise omission, truncation) and 16 unit tests in `Eleven.Domain.Tests/Auditing/`.
- T2: Added `AuditLog` entity/config, `AuditSaveChangesInterceptor`, `Permissions.AuditRead`, `AddAuditLogs` migration, and `AuditLogInterceptorTests` (2/2 passing).
- T3: Implemented `IAuditLogQueryService` / `AuditLogQueryService`, `AuditLogDtos`, `AuditLogQueryValidator`, `AdminAuditLogsController` (`GET /api/v1/admin/audit-logs`, `audit.read`), and `AdminAuditLogsTests` (2/2 passing).
- T4: Added `M11SecurityAndArchitectureTests` (6/6 passing), added `X-Content-Type-Options: nosniff` to `SecurityHeadersMiddleware`, guarded `Program.cs` startup migration/seed with `Database:AutoMigrate`, and added `tzdata` to `Dockerfile`.
- T5: Added `IndexAndQueryAuditTests` (3/3 passing) confirming 100% FK/filter index coverage (no migration needed) and constant O(1) SQL query counts via `DbCommandInterceptor`.
- T6: Polished `SwaggerConfiguration` (`CustomSchemaIds`, `OpenApiInfo`, XML comments, Bearer JWT) and controller XML summaries; added `SwaggerOpenApiTests` (1/1 passing, 0 build warnings).
- T7: Implemented `ISeedDataService` / `SeedDataService` + `SeedOptions` (`Seeding:DemoDataEnabled` off by default, password from `Seeding:DemoUserPassword`), wired in `DependencyInjection.cs`/`Program.cs`/`appsettings.json`, and `SeedDataServiceTests` (2/2 passing).
- T8: Closed M11 & Phase A with polished `README.md`, `docs/m11-hardening.md`, synced `docs/04-api-design.md`, 0-warning build, and full `dotnet test` green (`Domain 325/325`, `Application 127/127`, `Integration 495/495`; `947/947` total).

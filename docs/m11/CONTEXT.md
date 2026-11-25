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

## Done Log
- T1: Pure `AuditAction`, `AuditPropertyChange`, `AuditPayloadBuilder` (secret redaction, noise omission, truncation) and 16 unit tests in `Eleven.Domain.Tests/Auditing/`.
- T2: Added `AuditLog` entity/config, `AuditSaveChangesInterceptor`, `Permissions.AuditRead`, `AddAuditLogs` migration, and `AuditLogInterceptorTests` (2/2 passing).
- T3: Implemented `IAuditLogQueryService` / `AuditLogQueryService`, `AuditLogDtos`, `AuditLogQueryValidator`, `AdminAuditLogsController` (`GET /api/v1/admin/audit-logs`, `audit.read`), and `AdminAuditLogsTests` (2/2 passing).

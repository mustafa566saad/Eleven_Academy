# Eleven Academy Backend

## Local Development Setup

### Prerequisites
- Docker Desktop
- .NET 10 SDK

### Setting Secrets (required before first run)

All sensitive values are **excluded from appsettings.json**. Use `dotnet user-secrets` for local development:

```bash
cd d:\projects\Eleven_Academy

dotnet user-secrets set "Jwt:Key" "<your-random-key-at-least-32-bytes>" --project src/Eleven.Api
dotnet user-secrets set "SuperAdmin:Email" "admin@example.com"            --project src/Eleven.Api
dotnet user-secrets set "SuperAdmin:Password" "YourStr0ng!Password"       --project src/Eleven.Api
dotnet user-secrets set "SuperAdmin:FirstName" "Super"                    --project src/Eleven.Api
dotnet user-secrets set "SuperAdmin:LastName" "Admin"                     --project src/Eleven.Api
dotnet user-secrets set "SuperAdmin:Phone" "+1234567890"                  --project src/Eleven.Api
dotnet user-secrets set "ConnectionStrings:Default" "Server=localhost,1433;Database=ElevenAcademy;User Id=sa;Password=<SA_PASSWORD>;TrustServerCertificate=true" --project src/Eleven.Api
```

### Docker Compose

Copy `.env.example` to `.env` and fill in your values, then:

```bash
docker compose up -d   # starts SQL Server
dotnet run --project src/Eleven.Api
```

> **Never commit `.env`, `appsettings.*.local.json`, or `secrets.json` to source control.**
> These are listed in `.gitignore`.

### Running Tests

```bash
dotnet test                                      # all tests
dotnet test tests/Eleven.Domain.Tests            # unit tests only
dotnet test tests/Eleven.Api.IntegrationTests    # integration tests (uses in-memory config)
```

### Environment Variables Reference

| Variable | Description |
|---|---|
| `Jwt__Key` | JWT signing key, min 32 UTF-8 bytes |
| `SA_PASSWORD` | SQL Server SA password |
| `SUPERADMIN_EMAIL` | Seed super-admin email |
| `SUPERADMIN_PASSWORD` | Seed super-admin password |
| `SUPERADMIN_FIRSTNAME` | Seed super-admin first name |
| `SUPERADMIN_LASTNAME` | Seed super-admin last name |
| `SUPERADMIN_PHONE` | Seed super-admin phone |
| `CORS_ORIGIN` | Allowed frontend origin, e.g. `http://localhost:4200` |


---

## Core Architecture Patterns (M3+)

### 1. Deletion Guards (`IDeletionGuard<TEntity>`)
Protects aggregate roots and catalog entities from deletion when active dependencies or child records exist (e.g. preventing instructor deletion when assigned to courses).
- **Interface**: `Eleven.Application.Common.Interfaces.IDeletionGuard<TEntity>` with `Task<Result> CanDeleteAsync(Guid id, CancellationToken ct)`.
- **Usage**: Handlers inject `IEnumerable<IDeletionGuard<TEntity>>`, evaluate all registered guards, and return the first failure (HTTP 409 Conflict) before deleting.
- **Registration**: Auto-discovered by `Eleven.Application.DependencyInjection` across the assembly.

### 2. Scoped Reorder Helper (`DisplayOrderReorderer`)
Provides safe, scoped, atomic reordering for entities implementing `IHasDisplayOrder`.
- **Interface & Impl**: `IDisplayOrderReorderer` / `DisplayOrderReorderer`.
- **Validation**: Strict exact-set validation against the scoped `IQueryable<TEntity>` (rejects duplicate, missing, or extra IDs).
- **Concurrency**: Updates `DisplayOrder` (1-based) within a transaction using `IsolationLevel.RepeatableRead`.
- **Create Order**: `GetNextOrderAsync` computes the next display order (`max + 1`) at creation time.

### 3. Entity Image Upload (`IEntityImageUploadService`)
Standardized handling of entity image assets (e.g. instructor photos, course thumbnails).
- **Service**: `IEntityImageUploadService` / `EntityImageUploadService`.
- **Validation**: Enforces allowed extensions (`.jpg`, `.jpeg`, `.png`, `.webp` strictly; SVG and non-images rejected) + MIME check + magic bytes signature check via `FileSignatureValidator`.
- **Storage**: Saves files under `public/{folder}` using `IFileStorage` (enabling anonymous caching/delivery via `/api/v1/files/{key}`).
- **Replacement**: Atomically removes and replaces previous file storage keys upon update.

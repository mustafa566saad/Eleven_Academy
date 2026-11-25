# Eleven Academy Backend

Backend API for **Eleven Academy** — a Clean Architecture Modular Monolith built with **.NET 10** and **ASP.NET Core Web API**.

## Tech Stack

- **Runtime & Framework**: .NET 10, ASP.NET Core Web API (URL-segment versioning `/api/v1/`)
- **Database**: SQL Server + Entity Framework Core 10 (code-first migrations, global soft-delete filters, `AuditSaveChangesInterceptor`)
- **Identity & Auth**: ASP.NET Core Identity, JWT Bearer access tokens (15m) + rotating refresh tokens (7d), dynamic DB-backed RBAC permissions
- **Localization**: Bilingual Arabic (`ar`, default) & English (`en`) via `Accept-Language` header or `?lang=` query parameter
- **Email & Notifications**: MailKit SMTP (`SmtpEmailService`) + in-app notifications + background reminder jobs
- **Validation & Mapping**: FluentValidation, Mapperly (source-generated)
- **Observability & Docs**: Serilog (console + rolling file), RFC 7807 `ProblemDetails`, Swagger / OpenAPI 3.x with XML docs, `/health` probes
- **Testing & Containers**: xUnit, FluentAssertions, Testcontainers (MS SQL), multi-stage `Dockerfile` (non-root `app` user + `tzdata`) & `docker-compose.yml`

---

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/) (required for local SQL Server and Testcontainers integration tests)

---

## Quick Start (Local Development)

### 1. Clone & Configure Secrets

All sensitive values are **excluded from `appsettings.json`**. Configure local development secrets via `dotnet user-secrets`:

```bash
git clone <repo-url>
cd Eleven_Academy

# Required secrets
dotnet user-secrets set "ConnectionStrings:Default" "Server=localhost,1433;Database=ElevenAcademy;User Id=sa;Password=<SA_PASSWORD>;TrustServerCertificate=true" --project src/Eleven.Api
dotnet user-secrets set "Jwt:Key" "<random-key-at-least-32-utf8-bytes>" --project src/Eleven.Api
dotnet user-secrets set "SuperAdmin:Email" "admin@eleven.local" --project src/Eleven.Api
dotnet user-secrets set "SuperAdmin:Password" "<Strong!Password123>" --project src/Eleven.Api
dotnet user-secrets set "SuperAdmin:FirstName" "Super" --project src/Eleven.Api
dotnet user-secrets set "SuperAdmin:LastName" "Admin" --project src/Eleven.Api
dotnet user-secrets set "SuperAdmin:Phone" "+201000000000" --project src/Eleven.Api

# Optional: override CORS origins (defaults to http://localhost:4200 in appsettings.json)
dotnet user-secrets set "Cors:AllowedOrigins:0" "http://localhost:4200" --project src/Eleven.Api

# Optional: SMTP email delivery (disabled by default: Smtp:Enabled = false)
dotnet user-secrets set "Smtp:Enabled" "true" --project src/Eleven.Api
dotnet user-secrets set "Smtp:Host" "smtp.example.com" --project src/Eleven.Api
dotnet user-secrets set "Smtp:Username" "<smtp-user>" --project src/Eleven.Api
dotnet user-secrets set "Smtp:Password" "<smtp-password>" --project src/Eleven.Api

# Optional: idempotent demo dataset seeding (disabled by default: Seeding:DemoDataEnabled = false)
dotnet user-secrets set "Seeding:DemoDataEnabled" "true" --project src/Eleven.Api
dotnet user-secrets set "Seeding:DemoUserPassword" "<Demo!Password123>" --project src/Eleven.Api
```

> **Never commit `.env`, `appsettings.*.local.json`, or `secrets.json` to source control.**

### 2. Start SQL Server & Run the API

Copy `.env.example` to `.env` and fill in the required variables, then:

```bash
docker compose up -d          # starts SQL Server (or full stack)
dotnet run --project src/Eleven.Api
```

- **Swagger UI** (Development): `https://localhost:<port>/swagger`
- **Health Check**: `https://localhost:<port>/health`

---

## Migrations & Demo Seeding

- **Auto-migration guard (`Database:AutoMigrate`)**: Defaults to `true` in `Development` (and `Testing`), and **`false` in `Production`**.
- **Manual EF Core CLI commands** (run from solution root):

```bash
# Apply pending migrations
dotnet ef database update --project src/Eleven.Infrastructure --startup-project src/Eleven.Api

# Generate an idempotent SQL script for Production deployments
dotnet ef migrations script --idempotent --project src/Eleven.Infrastructure --startup-project src/Eleven.Api -o migrate.sql
```

- **Demo Seeding (`Seeding:DemoDataEnabled`)**: Off by default. When enabled alongside `Seeding:DemoUserPassword`, `SeedDataService` idempotently seeds an instructor, bilingual course (`demo-dotnet-backend`), monthly pricing plan, open cohort (`DEMO-2026-A`) with 2 sessions, and 2 enrolled students.

---

## Running Tests

Integration tests automatically spin up an isolated SQL Server container via **Testcontainers** (Docker Desktop must be running):

```bash
dotnet build -nologo -v q                                 # verify 0 warnings
dotnet test                                               # full suite (Domain + Application + Integration)
dotnet test tests/Eleven.Domain.Tests                     # unit tests only
dotnet test tests/Eleven.Application.Tests                # application tests only
dotnet test tests/Eleven.Api.IntegrationTests             # integration tests (requires Docker)
```

---

## Environment Variables Reference

| Variable | Required | Description |
|---|---|---|
| `ConnectionStrings__Default` | Yes | SQL Server connection string |
| `Jwt__Key` | Yes | JWT signing key (min 32 UTF-8 bytes) |
| `SA_PASSWORD` | Docker | SQL Server SA password |
| `SUPERADMIN_EMAIL` / `SUPERADMIN_PASSWORD` | Yes | Initial SuperAdmin account credentials |
| `SUPERADMIN_FIRSTNAME` / `SUPERADMIN_LASTNAME` / `SUPERADMIN_PHONE` | Optional | SuperAdmin profile metadata |
| `CORS_ORIGIN` / `Cors__AllowedOrigins__0` | Yes | Allowed frontend origin (no `*` wildcards) |
| `Database__AutoMigrate` | Optional | `true`/`false` (defaults to `false` in Production) |
| `Seeding__DemoDataEnabled` / `Seeding__DemoUserPassword` | Optional | Enables idempotent demo data seeding |
| `Smtp__Enabled` / `Smtp__Host` / `Smtp__Port` / `Smtp__Username` / `Smtp__Password` | Optional | SMTP email delivery settings |
| `Academy__TimeZone` | Optional | IANA timezone for academy dates (default `Africa/Cairo`) |

---

## Core Architecture Patterns

- **Clean Architecture & Dependency Rule**: `Domain` (zero external deps) ← `Application` ← `Infrastructure` ← `Api`.
- **`Result<T>` & RFC 7807 `ProblemDetails`**: Business failures return `Result<T>` rather than throwing exceptions.
- **Deletion Guards (`IDeletionGuard<TEntity>`)**: Prevents soft-deleting parent entities when active child dependencies exist (`409 Conflict`).
- **Scoped Reorder Helper (`IDisplayOrderReorderer`)**: Atomic exact-set reordering (`IsolationLevel.RepeatableRead`) for `IHasDisplayOrder` entities.
- **Entity Image Upload (`IEntityImageUploadService`)**: Strict extension allowlist + MIME + magic-bytes validation (`FileSignatureValidator`).
- **Audit Trail (`AuditSaveChangesInterceptor`)**: Populates `IAuditable` fields and persists redacted `AuditLog` diffs atomically on authenticated writes.

---

## Architecture & Milestone Documentation

- **System Architecture & Specs**:
  - [docs/02-architecture.md](docs/02-architecture.md) — Clean Architecture layout & layer boundaries
  - [docs/03-domain-model.md](docs/03-domain-model.md) — Entities, relationships & invariants
  - [docs/04-api-design.md](docs/04-api-design.md) — API conventions & endpoint design
  - [docs/05-roadmap.md](docs/05-roadmap.md) — Phase A milestone roadmap (M0–M11)
- **Canonical Milestone References**:
  - [docs/m3-catalog.md](docs/m3-catalog.md) — Courses, Instructors, Cohorts & Sessions
  - [docs/m4-pricing.md](docs/m4-pricing.md) — Pricing Plans, Packages & Discounts
  - [docs/m5-enrollment.md](docs/m5-enrollment.md) — Enrollments, Installments & Cash Payments
  - [docs/m6-student-portal.md](docs/m6-student-portal.md) — Materials, Assignments & Submissions
  - [docs/m7-attendance.md](docs/m7-attendance.md) — Session Attendance & Cohort Summaries
  - [docs/m8-evaluations.md](docs/m8-evaluations.md) — Rubrics, Evaluations & Student Progress
  - [docs/m9-notifications.md](docs/m9-notifications.md) — Announcements, In-App Notifications & SMTP Email
  - [docs/m10-reports.md](docs/m10-reports.md) — Admin Dashboard & Reporting Endpoints
  - [docs/m11-hardening.md](docs/m11-hardening.md) — Audit Log, Security/Perf Audits, OpenAPI & Seeding

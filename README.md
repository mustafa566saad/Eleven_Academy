# Eleven Academy | Admissions and learning API

## The problem

**Two people try to claim the last seat in a course at the same time. Which request succeeds?**

An admissions officer approves a pending application while a colleague enrolls another student directly. Both screens showed one available seat. Both students may also be using the last redemption of a promotion. A check made when either page loaded is already out of date.

## How I solved it

I built the backend for Eleven Academy as a **.NET 10 modular monolith**. I put the final decision in a SQL Server transaction shared by competing admissions operations. Each writer checks the state left by the previous committed transaction. A separate operation record lets a client safely repeat an unchanged request after a lost response.

[Explore the academy](https://eleven-academy-front-end.elevenacademy11m.workers.dev/en) · [Frontend repository](https://github.com/mustafa566saad/Eleven_Academy_FrontEnd) · [API contract](docs/04-api-design.md) · [Local setup](#quick-start-local-development)

![Two requests compete for a single seat. Exactly one succeeds.](images/last-seat.svg)

### How I test that decision

The [admissions integration test](tests/Eleven.Api.IntegrationTests/Admissions/AdmissionsTests.cs#L254-L278) starts two HTTP operations concurrently. One approves an application. The competing request either approves a second application or uses the direct enrollment endpoint. The test varies the capacity and promotion limit.

This is the assertion that matters most in that scenario.

```csharp
responses.Count(x => x.IsSuccessStatusCode).Should().Be(1);
```

The same suite covers a package that needs two seats but consumes one promotion use, and a payment that arrives as an approval expires.

## Architecture

I kept one deployable API because admissions, pricing and payment records need to change together. Four projects separate business rules, use cases, external services and HTTP delivery.

![Four .NET projects and their compile-time dependencies](images/architecture.svg)

| Project | Responsibility | Example |
| --- | --- | --- |
| [Domain](src/Eleven.Domain) | Entities, value objects and business invariants | [Enrollment request](src/Eleven.Domain/Admissions/EnrollmentRequest.cs) |
| [Application](src/Eleven.Application) | Use cases, service contracts, validators and DTOs | [Admissions contract](src/Eleven.Application/Admissions/IAdmissions.cs) |
| [Infrastructure](src/Eleven.Infrastructure) | SQL transactions, persistence and service implementations | [Admissions service](src/Eleven.Infrastructure/Catalog/Admissions/AdmissionService.cs) |
| [API](src/Eleven.Api) | Versioned endpoints, authorization, middleware and dependency injection | [Review endpoints](src/Eleven.Api/Controllers/AdminEnrollmentRequestsController.cs) |

## Engineering decisions

### Coordinate writes across API instances

The [transaction helper](src/Eleven.Infrastructure/Catalog/Admissions/AdmissionTransaction.cs) starts a serializable transaction and obtains a transaction-owned exclusive lock using SQL Server’s `sp_getapplock`. Successful operations save and commit together. A stale update or lock timeout becomes a conflict the client can handle.

The trade-off is concurrency. A single admissions lock can make unrelated cohorts wait behind one another. I would measure lock wait times and conflict rates before splitting the lock by resource. A package spanning multiple cohorts would then need a consistent lock order.

### Distinguish a payment retry from a second payment

Suppose a cashier records EGP 100 and the response disappears. The client needs to know whether retrying will record another EGP 100. The [operation handler](src/Eleven.Infrastructure/Catalog/Admissions/AdmissionService.cs) looks up the authenticated actor and request key, then compares the payload hash.

| Request | Server behavior |
| --- | --- |
| New operation key | Run the operation and store its successful response in the transaction. |
| Same actor, same key, same payload | Return the saved response. |
| Same actor and key, changed payload | Return an idempotency conflict. |
| A genuine second payment | Use a new key, even when the amount is identical. |

### Keep approval, enrollment and cash records separate

A pending request holds no seat. Approval can reserve capacity and promotion usage until a deadline. On a monthly plan, the first required installment can activate enrollment while a balance remains outstanding. When an approval expires, the system releases reservations and preserves partial cash records for reconciliation.

[Student workflow](src/Eleven.Api/Controllers/MeEnrollmentRequestsController.cs) · [Background processing](src/Eleven.Infrastructure/Notifications/AdmissionWorker.cs) · [Frontend contract](docs/ENROLLMENT_REQUESTS_FRONTEND_GUIDE.md)

### Isolate authentication limits

I partitioned sliding-window counters by policy and client IP. Login, token refresh and password recovery each have a dedicated policy. Email confirmation and resend share one, and the remaining authentication actions use a general policy. A throttled login therefore leaves password recovery available.

The API sends HTTP 429 with localized Problem Details and a `Retry-After` header. The frontend uses that value for its countdown. The limits are configurable. These in-process counters apply per running API instance.

[Policy definitions](src/Eleven.Api/Program.cs) · [Endpoint mapping](src/Eleven.Api/Controllers/AuthController.cs) · [Rate-limit tests](tests/Eleven.Api.IntegrationTests/Security/AuthRateLimitTests.cs)

## Beyond admissions

| Area | What the API supports |
| --- | --- |
| Catalog and pricing | Courses, instructors, cohorts, sessions, packages, plans and targeted promotions |
| Learning | Materials, assignments, submissions, attendance, rubrics and evaluations |
| Operations | Installments, cash receipts, refunds, reporting and audit history |
| Communication | Arabic and English content, announcements, in-app notifications and SMTP delivery |

## Verification

I ran both unit test projects at [revision c2705ca](https://github.com/mustafa566saad/Eleven_Academy/commit/c2705ca8380e547170f79836ffa03db47fc3bf92).

| Suite | Passed | Failed | Skipped |
| --- | ---: | ---: | ---: |
| [Domain](tests/Eleven.Domain.Tests) | 330 | 0 | 0 |
| [Application](tests/Eleven.Application.Tests) | 131 | 0 | 0 |
| **Total** | **461** | **0** | **0** |

The SQL Server integration scenarios above are separate from these totals. They require Docker and Testcontainers. See [Running Tests](#running-tests) for reproduction steps.

## Delivery and operations

The [GitHub Actions workflow](.github/workflows/deploy.yml) publishes the API in Release mode for deployment to MonsterASP. The repository also includes a [multi-stage Dockerfile](Dockerfile) and a [Compose configuration](docker-compose.yml) for the API and SQL Server.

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
git clone https://github.com/mustafa566saad/Eleven_Academy.git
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

Create a local `.env` with `SA_PASSWORD` matching the SQL Server password in user secrets. Start the database container, then run the API on the host.

```bash
docker compose up -d sqlserver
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
  - [docs/m6-portal.md](docs/m6-portal.md) — Materials, Assignments & Submissions
  - [docs/m7-attendance.md](docs/m7-attendance.md) — Session Attendance & Cohort Summaries
  - [docs/m8-evaluations.md](docs/m8-evaluations.md) — Rubrics, Evaluations & Student Progress
  - [docs/m9-notifications.md](docs/m9-notifications.md) — Announcements, In-App Notifications & SMTP Email
  - [docs/m10-reports.md](docs/m10-reports.md) — Admin Dashboard & Reporting Endpoints
  - [docs/m11-hardening.md](docs/m11-hardening.md) — Audit Log, Security/Perf Audits, OpenAPI & Seeding

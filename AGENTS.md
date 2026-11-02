# AGENTS.md — AI Agent Rules for Eleven Academy Backend

This file is the single source of truth for any AI agent (or human) working in this repository.
Read it before touching any code.

---

## 1. Repository at a Glance

| Item | Value |
|------|-------|
| Platform | .NET 10, ASP.NET Core Web API |
| Architecture | Clean Architecture, Modular Monolith |
| Database | SQL Server via EF Core (code-first) |
| Auth | ASP.NET Core Identity + JWT + rotating refresh tokens |
| Currency | EGP |
| Timezone | UTC stored; display in Africa/Cairo |
| Languages | Arabic (ar) + English (en) |
| Test runner | xUnit + FluentAssertions + Testcontainers |

---

## 2. Solution Layout

```
src/
  Eleven.Domain/           ← Pure C#. NO framework dependencies. Business rules live here.
  Eleven.Application/      ← Feature folders. Interfaces, commands, queries, validators, DTOs.
  Eleven.Infrastructure/   ← EF Core, Identity, JWT, file storage, email, notification stubs.
  Eleven.Api/              ← Controllers, middleware, DI composition root, OpenAPI.
tests/
  Eleven.Domain.Tests/
  Eleven.Application.Tests/
  Eleven.Api.IntegrationTests/
docs/                      ← Architecture docs. Keep them updated.
AGENTS.md                  ← This file.
Dockerfile
docker-compose.yml
```

---

## 3. Dependency Rules (NEVER violate)

```
Domain       ← no external deps
Application  ← Domain only
Infrastructure ← Domain + Application + EF Core + third-party libs
Api          ← Application + Infrastructure (DI only)
```

- **Domain must have zero NuGet package references** (except possibly `System.*`).
- **Application must not reference EF Core types** — use interfaces.
- **Controllers must contain zero business logic** — parse request, call service, return result.

---

## 4. Architecture Patterns (follow strictly)

- **Result<T>**: use for all expected failures (not exceptions). Never throw for business-logic failures.
- **ProblemDetails**: all error responses must be RFC 7807 ProblemDetails via global exception middleware.
- **Feature folders** in Application: `Courses/Commands/`, `Courses/Queries/`, `Courses/DTOs/`, etc.
- **Simple application service handlers** — do NOT add MediatR (commercial license concern for large usage; rejected in ADR-003).
- **Mapperly** for source-generated mapping (Apache 2.0). Do NOT use AutoMapper.
- **FluentValidation** for all input validation — always in Application layer, never in Domain.
- **Soft delete** via `ISoftDeletable` interface + EF Core global query filter.
- **Audit log** via EF Core `SaveChangesInterceptor` for admin writes.
- **Pagination**: all list endpoints use `PagedResult<T>` with `page` / `pageSize` / `totalCount`.

---

## 5. Abstractions Behind Interfaces (NEVER call concrete impl from Application)

| Abstraction | Interface | v1 Impl |
|-------------|-----------|---------|
| File storage | `IFileStorage` | `LocalFileStorage` |
| Payment gateway | `IPaymentGateway` | `CashPaymentGateway` (no-op stub) |
| Live session | `ILiveSessionProvider` | `NoOpLiveSessionProvider` |
| Notifications | `INotificationSender` | `SmtpNotificationSender` |
| Email | `IEmailService` | `SmtpEmailService` |
| Clock | `IDateTimeProvider` | `SystemDateTimeProvider` |
| Current user | `ICurrentUserService` | `HttpContextCurrentUserService` |

---

## 6. How to Run Locally

```bash
# Prerequisites: Docker Desktop, .NET 10 SDK
cd d:\projects\Eleven_Academy
docker compose up -d          # starts SQL Server
dotnet user-secrets set "ConnectionStrings:Default" "Server=localhost,1433;Database=ElevenAcademy;User Id=sa;Password=YourStrong!Passw0rd;TrustServerCertificate=true" --project src/Eleven.Api
dotnet run --project src/Eleven.Api
# Swagger: https://localhost:7xxx/swagger
# Health:  https://localhost:7xxx/health
```

---

## 7. How to Run Tests

```bash
dotnet test                                        # all tests
dotnet test tests/Eleven.Domain.Tests             # unit tests only
dotnet test tests/Eleven.Api.IntegrationTests     # integration tests (requires Docker)
```

Integration tests spin up their own SQL Server via Testcontainers — do NOT point them at a shared DB.

---

## 8. How to Add a Feature

1. **Domain**: add entity in `Eleven.Domain/{Feature}/`; add value objects, invariants. No EF or framework refs.
2. **Application**: add `{Feature}/Commands/{Verb}{Noun}Command.cs` + `{Verb}{Noun}CommandHandler.cs`; add DTO; add validator.
3. **Infrastructure**: add EF Core configuration in `Eleven.Infrastructure/Persistence/Configurations/{Entity}Configuration.cs`; add migration.
4. **Api**: add controller in `Eleven.Api/Controllers/{Feature}Controller.cs`; inject application service; return results mapped to HTTP responses.
5. **Tests**: unit test handler + domain logic; integration test the endpoint.
6. **Docs**: update `03-domain-model.md` if schema changed, `04-api-design.md` if endpoints changed.

---

## 9. Database & Migrations

```bash
# Create migration (always run from solution root)
dotnet ef migrations add {MigrationName} --project src/Eleven.Infrastructure --startup-project src/Eleven.Api
# Apply migrations
dotnet ef database update --project src/Eleven.Infrastructure --startup-project src/Eleven.Api
```

- Never edit generated migration files manually unless fixing a tool error.
- Migration names: `Add{Entity}`, `Add{Feature}`, `Alter{Entity}_{ChangeDescription}`.
- Each migration runs on startup in Development; production uses explicit migration scripts.

---

## 10. Security Rules (NEVER break these)

- **Never log PII** (email, phone, name as structured log fields — use UserId only).
- **Never return stack traces** to clients in production.
- **Always check resource ownership** — student endpoints must verify the resource belongs to the authenticated user.
- **Always check both authentication + permission** on admin endpoints — not just one.
- **File uploads**: validate extension allowlist + MIME type sniff; never trust client-supplied Content-Type alone.
- **Secrets** go in environment variables or `dotnet user-secrets` — NEVER in `appsettings.json` committed to source control.

---

## 11. Do / Don't Quick Reference

| ✅ DO | ❌ DON'T |
|-------|---------|
| Return `Result<T>` for expected failures | Throw exceptions for business logic |
| Keep controllers thin | Put business logic in controllers |
| Add DB index for every FK and filter column | Leave N+1 queries unfixed |
| Use `IDateTimeProvider` for all DateTime.Now | Call `DateTime.UtcNow` directly in business code |
| Write a unit test for every business rule | Skip tests because it "seems obvious" |
| Use permission codes as constants | Hardcode permission strings everywhere |
| Keep Domain free of framework references | Reference EF Core from Domain |
| Use Mapperly for mapping | Use AutoMapper or hand-write mapping in controllers |
| Follow conventional commits | Write vague commit messages like "fix stuff" |
| Update docs when schema or API changes | Let docs drift from the code |

---

## 12. Localization Rules

- All user-facing content (course titles, descriptions, FAQ, testimonials, site settings) must use translation tables (e.g., `CourseTranslation`, `SiteSettingTranslation`).
- API reads language from `Accept-Language` header → fallback to `?lang=` param → fallback to `en`.
- Error messages must be localized. Use `IStringLocalizer<T>` or resource files.
- Never hardcode Arabic or English text in code — always load from DB or resource files.

---

## 13. Current Milestone

See [`docs/05-roadmap.md`](docs/05-roadmap.md) for the active milestone and its definition of done.
Check the milestone before starting any work so you build the right thing in the right order.


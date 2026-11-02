# Eleven Academy – Coding Standards

> These standards apply to all code in the `Eleven.*` solution. Every contributor (human or AI) must follow them. Non-conformant code must be corrected before merging.

---

## 1. Naming Conventions

### Namespaces

Follow the pattern `Eleven.{Layer}.{Feature}`:

```
Eleven.Domain
Eleven.Domain.Courses
Eleven.Application
Eleven.Application.Courses.Commands
Eleven.Application.Courses.Queries
Eleven.Infrastructure.Persistence
Eleven.Infrastructure.Storage
Eleven.Api.Controllers.V1
```

Feature sub-namespaces are introduced only when a layer has more than one feature. Keep nesting shallow (max 3 segments after the layer).

### General Casing Rules

| Construct | Convention | Example |
|-----------|------------|---------|
| Class | PascalCase | `EnrollmentService` |
| Interface | `I` prefix + PascalCase | `ICurrentUserService` |
| Async method | PascalCase + `Async` suffix | `CreateEnrollmentAsync` |
| Private field | `_camelCase` | `_enrollmentRepository` |
| Local variable | camelCase | `enrollmentResult` |
| Constant | PascalCase or SCREAMING_SNAKE only for true constants | `MaxInstallments` |
| Enum type | PascalCase | `PaymentStatus` |
| Enum value | PascalCase | `PaymentStatus.Pending` |

### DTOs

| Purpose | Suffix | Example |
|---------|--------|---------|
| API input (request body / query) | `Request` | `CreateCourseRequest` |
| API output (response body) | `Response` | `CourseDetailResponse` |
| Internal transfer between layers | `Dto` | `PriceBreakdownDto` |

### Commands & Queries (CQRS-style)

```
{Verb}{Noun}Command          → CreateEnrollmentCommand
{Verb}{Noun}CommandHandler   → CreateEnrollmentCommandHandler
Get{Noun}Query               → GetCourseDetailQuery
Get{Noun}QueryHandler        → GetCourseDetailQueryHandler
```

### Validators

```
{Noun}Validator   (e.g., CreateCourseRequestValidator)
```

Validators live in the same feature folder as their command or query.

### EF Core Configurations

```csharp
// One file per entity:
CourseConfiguration : IEntityTypeConfiguration<Course>
EnrollmentConfiguration : IEntityTypeConfiguration<Enrollment>
```

### Controllers

- Class name: `{Noun}Controller` (e.g., `CoursesController`, `EnrollmentsController`)
- Method names describe the **action**, not the HTTP verb:

```csharp
// ✅ Correct
[HttpGet("{id}")]
public Task<IActionResult> GetCourseDetail(Guid id, ...) { }

// ❌ Wrong
[HttpGet("{id}")]
public Task<IActionResult> Get(Guid id, ...) { }
```

### Allowed Abbreviations

Only well-known abbreviations are permitted. Do **not** invent new ones.

| Allowed | Meaning |
|---------|---------|
| `Id` | Identifier |
| `Dto` | Data Transfer Object |
| `Url` | Uniform Resource Locator |
| `Api` | Application Programming Interface |
| `Jwt` | JSON Web Token |
| `Smtp` | Simple Mail Transfer Protocol |
| `Db` | Database (only in infrastructure) |

---

## 2. Error Handling

### Domain Errors

Domain operations return `Result<T>` — never throw exceptions for expected failures:

```csharp
// ✅ Correct
public Result<Enrollment> Enroll(Student student, Cohort cohort)
{
    if (cohort.IsFull)
        return Result<Enrollment>.Failure(EnrollmentErrors.CohortFull);
    // ...
    return Result<Enrollment>.Success(enrollment);
}

// ❌ Wrong
public Enrollment Enroll(Student student, Cohort cohort)
{
    if (cohort.IsFull)
        throw new InvalidOperationException("Cohort is full");
    // ...
}
```

### Validation Errors (400)

- Use FluentValidation in the Application layer
- A pipeline behavior runs validation before every command/query handler
- Validation failures produce HTTP 400 with a `ProblemDetails` body containing an `errors` dictionary:

```json
{
  "type": "https://tools.ietf.org/html/rfc7807",
  "title": "Validation failed",
  "status": 400,
  "errors": {
    "Email": ["'Email' is not a valid email address."],
    "Price": ["'Price' must be greater than 0."]
  }
}
```

### Not Found (404)

```csharp
// Application handler
var course = await _repo.FindByIdAsync(id);
if (course is null)
    return Result<CourseDetailResponse>.Failure(Error.NotFound("Course", id));

// Global middleware maps Error.NotFound → HTTP 404 ProblemDetails
```

### Unauthorized / Forbidden (401 / 403)

- 401: unauthenticated caller — returned by ASP.NET Core auth middleware automatically
- 403: authenticated but insufficient permission — returned by authorization middleware or explicit policy check
- Never expose why a resource was not found vs. forbidden in the same error (avoid IDOR enumeration)

### Unexpected Errors (500)

- Global exception middleware catches all unhandled exceptions
- Returns HTTP 500 with a generic `ProblemDetails` body (no stack trace, no internal message in production)
- Full exception detail is logged (with correlation ID) via Serilog

```json
{
  "type": "https://tools.ietf.org/html/rfc7807",
  "title": "An unexpected error occurred.",
  "status": 500,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01"
}
```

### Log Levels

| Situation | Level |
|-----------|-------|
| Incoming request handled successfully | `Information` |
| Business rule violation (expected failure) | `Debug` / `Information` |
| Auth failure (invalid credentials, lockout) | `Warning` |
| Validation failure | `Warning` |
| Unexpected exception | `Error` |
| Critical infrastructure failure | `Critical` |

---

## 3. Validation Rules

### Where Validation Lives

All input validation is in the **Application layer** using FluentValidation. The API layer does **not** contain any validation logic.

```
Eleven.Application/
  Courses/
    Commands/
      CreateCourse/
        CreateCourseCommand.cs
        CreateCourseCommandHandler.cs
        CreateCourseRequestValidator.cs   ← validation here
```

### Pipeline Behavior

A `ValidationPipelineBehavior<TRequest, TResponse>` runs all registered validators before the handler executes. If any validator fails, the handler is never invoked and a validation error `Result` is returned.

### Standard Rules

Apply the following rules consistently:

| Rule | FluentValidation expression |
|------|-----------------------------|
| Required string | `.NotEmpty()` |
| String max length | `.MaximumLength(n)` |
| Valid enum value | `.IsInEnum()` |
| Positive amount | `.GreaterThan(0)` |
| Future date | `.GreaterThan(DateTime.UtcNow)` |
| Valid email | `.EmailAddress()` |
| Valid URL | `.Must(uri => Uri.TryCreate(uri, UriKind.Absolute, out _))` |

### File Upload Validation

Validate file uploads at the Application boundary before passing to `IFileStorage`:

1. **Extension allowlist**: Only permit `.jpg`, `.jpeg`, `.png`, `.gif`, `.pdf`, `.mp4` (configurable)
2. **MIME type sniffing**: Read magic bytes (file signature); do not trust the `Content-Type` header alone
3. **Max file size**: Configurable via `appsettings` (`FileStorage:MaxFileSizeBytes`); default 50 MB
4. **Filename sanitization**: Strip path traversal characters; generate a server-side key instead of trusting the original filename

---

## 4. Testing Standards

### Project Structure

| Project | Scope | Frameworks |
|---------|-------|------------|
| `Eleven.Domain.Tests` | Pure domain logic, value objects, calculation services | xUnit, FluentAssertions |
| `Eleven.Application.Tests` | Command/query handlers with mocked dependencies | xUnit, FluentAssertions, NSubstitute (or Moq) |
| `Eleven.Api.IntegrationTests` | Full HTTP stack, real SQL Server via Testcontainers | xUnit, FluentAssertions, WebApplicationFactory, Testcontainers.MsSql |

### Test Naming

Pattern: `{Method}_{Scenario}_{ExpectedResult}`

```csharp
// ✅ Good
[Fact]
public void CalculatePrice_WithPercentageDiscount_ReturnsCorrectTotal() { }

[Fact]
public void Enroll_WhenCohortIsFull_ReturnsFailureResult() { }

[Fact]
public async Task LoginAsync_WithInvalidCredentials_ReturnsUnauthorized() { }

// ❌ Bad
[Fact]
public void Test1() { }

[Fact]
public void EnrollTest() { }
```

### No Production Database in Tests

- Unit tests: in-memory or pure C# — no DB at all
- Integration tests: Testcontainers spins up a real SQL Server container per test collection
- No test may connect to a shared or production database

### Test Doubles

Mock the following interfaces in unit and application-layer tests — do not use real implementations:

- `IFileStorage`
- `INotificationSender`
- `IEmailService`
- `ICurrentUserService`
- `IDateTimeProvider`

### Coverage Targets

| Layer | Minimum coverage |
|-------|-----------------|
| `Eleven.Domain` | **90%** line + branch |
| `Eleven.Application` | **80%** line |
| Integration tests | Cover **all critical paths** (auth flow, enrollment lifecycle, payment flow, permission enforcement) |

> Coverage is measured in CI. PRs that reduce coverage below the target require justification.

---

## 5. Code Organization

### File and Class Rules

- **One class per file.** No exceptions.
- **Folder = Namespace.** The directory structure must match the namespace.
- **Max file length: 300 lines.** If a class grows beyond 300 lines, extract responsibilities into new classes or use `partial` for generated code only.

### Controller Responsibilities

Controllers contain **HTTP concerns only**:

```csharp
// ✅ Correct — controller is thin
[HttpPost]
public async Task<IActionResult> CreateCourse(
    [FromBody] CreateCourseRequest request,
    CancellationToken ct)
{
    var command = new CreateCourseCommand(request.TitleAr, request.TitleEn, request.Price);
    var result = await _mediator.Send(command, ct);
    return result.IsSuccess
        ? CreatedAtAction(nameof(GetCourseDetail), new { id = result.Value.Id }, result.Value)
        : result.ToProblemDetails();
}

// ❌ Wrong — business logic in controller
[HttpPost]
public async Task<IActionResult> CreateCourse([FromBody] CreateCourseRequest request)
{
    if (await _db.Courses.AnyAsync(c => c.TitleAr == request.TitleAr))
        return BadRequest("Duplicate title");
    var course = new Course { ... };
    _db.Courses.Add(course);
    await _db.SaveChangesAsync();
    return Ok(course);
}
```

### Layer Boundaries

| Layer | What it contains | What it must NOT reference |
|-------|-----------------|---------------------------|
| `Eleven.Domain` | Entities, value objects, domain services, `Result<T>`, interfaces | EF Core, ASP.NET Core, any framework |
| `Eleven.Application` | Command/query handlers, validators, service interfaces, DTOs | EF Core `DbContext`, `HttpContext`, infrastructure concerns |
| `Eleven.Infrastructure` | EF Core contexts and configs, repository implementations, `IFileStorage`, `IEmailService` | `Eleven.Api` |
| `Eleven.Api` | Controllers, middleware, DI registration, `Program.cs` | Direct domain service calls (go through Application) |

### No Magic Strings

```csharp
// ✅ Correct
public static class PermissionCodes
{
    public const string ManageCourses = "courses.manage";
    public const string ViewReports = "reports.view";
}

// ❌ Wrong
[Authorize(Policy = "courses.manage")]   // magic string
```

### Configuration Over Hard-coding

Any value that may differ between environments must be in `appsettings.json`:

```json
{
  "FileStorage": {
    "RootPath": "/var/eleven/uploads",
    "MaxFileSizeBytes": 52428800,
    "AllowedExtensions": [".jpg", ".jpeg", ".png", ".pdf", ".mp4"]
  },
  "Auth": {
    "JwtSecret": "",
    "AccessTokenLifetimeMinutes": 15,
    "RefreshTokenLifetimeDays": 7,
    "LockoutMaxAttempts": 5,
    "LockoutDurationMinutes": 15
  },
  "RateLimiting": {
    "AuthEndpointsRequestsPerMinute": 5
  }
}
```

Secrets (`JwtSecret`, connection strings, SMTP credentials) must be in **environment variables or user secrets**, never in committed files.

---

## 6. Git Conventions

### Branch Naming

| Type | Pattern | Example |
|------|---------|---------|
| Feature | `feature/{milestone}-{short-description}` | `feature/m1-jwt-auth` |
| Bug fix | `fix/{short-description}` | `fix/cohort-capacity-check` |
| Documentation | `docs/{short-description}` | `docs/api-readme` |
| Refactoring | `refactor/{short-description}` | `refactor/extract-pricing-service` |
| Chore / tooling | `chore/{short-description}` | `chore/update-nuget-packages` |

### Commit Messages (Conventional Commits)

Format: `{type}: {short imperative description}`

| Type | Use when |
|------|----------|
| `feat:` | Adding new functionality |
| `fix:` | Fixing a bug |
| `docs:` | Documentation only |
| `test:` | Adding or modifying tests |
| `refactor:` | Restructuring without behavior change |
| `chore:` | Build scripts, package updates, CI |
| `perf:` | Performance improvement |

```
feat: add JWT access token generation with rotating refresh tokens
fix: prevent cohort over-enrollment when capacity is reached
test: add integration tests for full enrollment lifecycle
docs: update architecture diagram to reflect M3 entities
chore: upgrade EF Core to 9.0.x
```

### Never Commit

The following must never appear in the repository:

- Secrets of any kind (JWT keys, connection strings, SMTP passwords, API keys)
- `appsettings.Development.json` containing real values
- `.NET` user secrets files (`secrets.json`)
- `bin/`, `obj/`, `.vs/` directories
- IDE-specific files (`.idea/`, `.vscode/settings.json` with non-portable settings)

Enforce via `.gitignore` (already configured at project init).

### Pull Request Rules

- PR title must follow the same Conventional Commits format
- CI pipeline must pass: `dotnet build` + `dotnet test`
- No PR may be merged with failing tests or build errors
- Code review is required (at least one approval)

### Milestone Tagging

Each completed milestone is tagged on the `main` branch:

```
v0.M0   → Solution scaffold complete
v0.M1   → Identity & RBAC complete
v0.M2   → Public content complete
...
v0.M11  → Production-ready
```

---

## 7. Security Rules

### PII in Logs

Never log personally identifiable information in structured log fields:

```csharp
// ✅ Correct — log only the ID
_logger.LogWarning("Login failed for user {UserId}", user.Id);

// ❌ Wrong — email is PII
_logger.LogWarning("Login failed for {Email}", request.Email);
```

PII fields that must **not** appear in logs: email, phone number, full name, national ID, address.

### Error Responses

Production responses must never include:

- Stack traces
- Internal exception messages
- Database error details
- File paths or internal resource identifiers

Use a correlation / trace ID in the response so support staff can look up the full error in logs.

### Resource Ownership

Every student-scoped endpoint must verify ownership:

```csharp
// ✅ Correct — verify the enrollment belongs to the requesting student
var enrollment = await _repo.FindByIdAsync(enrollmentId);
if (enrollment is null || enrollment.StudentId != _currentUser.Id)
    return Result.Failure(Error.NotFound("Enrollment", enrollmentId));

// ❌ Wrong — any authenticated user can read any enrollment
var enrollment = await _repo.FindByIdAsync(enrollmentId);
```

### File Uploads

1. **Validate extension** against the configured allowlist before accepting the file
2. **Sniff MIME type** from file magic bytes — never trust the `Content-Type` header alone
3. **Generate a server-side storage key** (GUID-based) — never use the client-provided filename as-is
4. **Serve files via the authenticated endpoint** (`GET /api/v1/files/{key}`) — never expose the underlying filesystem path

### Secrets Management

| Secret | Where to store |
|--------|---------------|
| JWT secret key | Environment variable / user secrets |
| DB connection string | Environment variable / user secrets |
| SMTP credentials | Environment variable / user secrets |
| External API keys | Environment variable / user secrets |

In production, use a secrets manager (e.g., Azure Key Vault, AWS Secrets Manager) injected via the `IConfiguration` provider.

### Admin Endpoint Authorization

Every admin endpoint must verify **both** conditions:

1. The caller is authenticated (valid JWT)
2. The caller holds the required permission (dynamic policy check against the `Permission` table)

```csharp
// ✅ Correct
[Authorize]
[RequirePermission(PermissionCodes.ManageCourses)]
[HttpPost]
public async Task<IActionResult> CreateCourse(...) { }

// ❌ Wrong — only checks authentication, not the specific permission
[Authorize]
[HttpPost]
public async Task<IActionResult> CreateCourse(...) { }
```

Never rely on role names alone for fine-grained access control — always use the permission code so that access can be adjusted without code changes.

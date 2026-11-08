# 02 — Architecture

> **Status:** Living document — updated as the platform evolves.

---

## Table of Contents

1. [Solution Structure](#1-solution-structure)
2. [Layer Rules](#2-layer-rules)
3. [Application Feature Folders](#3-application-feature-folders)
4. [Key Abstractions](#4-key-abstractions)
5. [Patterns Used](#5-patterns-used)
6. [Request Flow](#6-request-flow)
7. [Infrastructure Implementations](#7-infrastructure-implementations)
8. [Future Live Sessions Plugin Point](#8-future-live-sessions-plugin-point)
9. [API Conventions](#9-api-conventions)

---

## 1. Solution Structure

```
Eleven_Academy/
├── src/
│   ├── Eleven.Domain/                  # Zero framework dependencies
│   ├── Eleven.Application/             # Business logic, interfaces, DTOs, validators
│   ├── Eleven.Infrastructure/          # EF Core, file storage, email, JWT, Identity
│   └── Eleven.Api/                     # Controllers, middleware, DI wiring, OpenAPI
├── tests/
│   ├── Eleven.Domain.Tests/
│   ├── Eleven.Application.Tests/
│   └── Eleven.Api.IntegrationTests/
├── docs/
├── AGENTS.md
├── Dockerfile
└── docker-compose.yml
```

### Project Responsibilities

| Project | Role | Key NuGet References |
|---|---|---|
| `Eleven.Domain` | Entities, value objects, domain events, domain services, aggregates, enums, exceptions | _(none — pure C#)_ |
| `Eleven.Application` | Use-case handlers, DTOs, validators, interfaces (ports), mapping helpers | FluentValidation, Mapperly |
| `Eleven.Infrastructure` | EF Core DbContext, repositories, Identity, JWT, file storage, email, external stubs | EF Core, ASP.NET Core Identity, MailKit |
| `Eleven.Api` | Controllers, middleware, DI registrations, OpenAPI, problem details | ASP.NET Core, Scalar/Swagger |

---

## 2. Layer Rules

```mermaid
flowchart TD
    A["Eleven.Api\n(Controllers · Middleware · DI)"]
    B["Eleven.Application\n(Handlers · DTOs · Validators · Interfaces)"]
    C["Eleven.Infrastructure\n(EF Core · Identity · JWT · File · Email)"]
    D["Eleven.Domain\n(Entities · Value Objects · Domain Events)"]

    A -->|"references (DI wiring only)"| C
    A --> B
    C --> B
    C --> D
    B --> D

    style D fill:#2d6a4f,color:#fff,stroke:#1b4332
    style B fill:#1d3557,color:#fff,stroke:#0d1f3c
    style C fill:#4a1942,color:#fff,stroke:#2d0f29
    style A fill:#780000,color:#fff,stroke:#4a0000
```

### Dependency Rules (enforced by project references)

- **Domain** → no dependencies (no NuGet packages, no framework references)
- **Application** → `Eleven.Domain` only; defines interfaces (ports) for infrastructure concerns
- **Infrastructure** → `Eleven.Domain` + `Eleven.Application` + EF Core + third-party libs
- **Api** → `Eleven.Application` + `Eleven.Infrastructure` *(DI wiring only — no business logic)*

> **Enforcement:** Use a ArchUnitNET or NDepend rule (or a simple test) that asserts `Application` has no reference to `Infrastructure`. This prevents accidental coupling.

---

## 3. Application Feature Folders

`Eleven.Application/` is organized by **business feature**, not by technical role. Each feature is self-contained.

```
Eleven.Application/
├── Common/
│   ├── Interfaces/          # Cross-cutting ports (IUnitOfWork, ICurrentUserService, etc.)
│   ├── Models/              # Result<T>, PagedResult<T>, ProblemDetail helpers
│   ├── Behaviors/           # ValidationBehavior (pipeline)
│   └── Exceptions/          # ApplicationException base types
│
├── Identity/
│   ├── Commands/            # LoginCommand, RegisterCommand, RefreshTokenCommand, ...
│   ├── Queries/             # GetCurrentUserQuery, GetUsersQuery, ...
│   ├── DTOs/                # UserDto, TokenDto, PermissionDto, ...
│   ├── Validators/          # LoginCommandValidator, RegisterCommandValidator, ...
│   └── Interfaces/          # ITokenService, IPermissionService, ...
│
├── Courses/
│   ├── Commands/            # CreateCourseCommand, UpdateCourseCommand, PublishCourseCommand, ...
│   ├── Queries/             # GetCoursesQuery, GetCourseBySlugQuery, GetInstructorCoursesQuery, ...
│   ├── DTOs/                # CourseDto, CourseListItemDto, InstructorDto, CohortDto, SessionDto, ...
│   ├── Validators/
│   └── Interfaces/          # ICourseRepository, IInstructorRepository, ICohortRepository, ...
│
├── Enrollments/
│   ├── Commands/            # EnrollStudentCommand, DropEnrollmentCommand, ...
│   ├── Queries/             # GetEnrollmentQuery, GetStudentEnrollmentsQuery, ...
│   ├── DTOs/                # EnrollmentDto, EnrollmentSummaryDto, ...
│   ├── Validators/
│   └── Interfaces/          # IEnrollmentRepository, ...
│
├── Payments/
│   ├── Commands/            # InitiateCashPaymentCommand, ConfirmPaymentCommand, ...
│   ├── Queries/             # GetPaymentQuery, GetPaymentsByEnrollmentQuery, ...
│   ├── DTOs/                # PaymentDto, CheckoutSessionDto, ...
│   ├── Validators/
│   └── Interfaces/          # IPaymentRepository, ...
│
├── Evaluations/
│   ├── Commands/            # CreateEvaluationCommand, SubmitEvaluationCommand, ...
│   ├── Queries/
│   ├── DTOs/                # EvaluationDto, GradeDto, ...
│   ├── Validators/
│   └── Interfaces/
│
├── Assignments/
│   ├── Commands/            # CreateAssignmentCommand, SubmitAssignmentCommand, GradeSubmissionCommand, ...
│   ├── Queries/
│   ├── DTOs/                # AssignmentDto, SubmissionDto, ...
│   ├── Validators/
│   └── Interfaces/
│
├── Attendance/
│   ├── Commands/            # RecordAttendanceCommand, BulkRecordAttendanceCommand, ...
│   ├── Queries/             # GetAttendanceReportQuery, ...
│   ├── DTOs/                # AttendanceDto, AttendanceReportDto, ...
│   ├── Validators/
│   └── Interfaces/
│
├── Materials/
│   ├── Commands/            # UploadMaterialCommand, DeleteMaterialCommand, ...
│   ├── Queries/             # GetMaterialsQuery, GetSignedUrlQuery, ...
│   ├── DTOs/                # MaterialDto, ...
│   ├── Validators/
│   └── Interfaces/
│
├── Content/                 # Public content & site settings
│   ├── Commands/            # UpdateSiteSettingCommand, ...
│   ├── Queries/             # GetSiteSettingsQuery, GetPublicPageQuery, ...
│   ├── DTOs/                # SiteSettingDto, PublicPageDto, ...
│   ├── Validators/
│   └── Interfaces/
│
├── Notifications/
│   ├── Commands/            # SendNotificationCommand, MarkAsReadCommand, ...
│   ├── Queries/             # GetUserNotificationsQuery, ...
│   ├── DTOs/                # NotificationDto, ...
│   ├── Validators/
│   └── Interfaces/
│
└── Dashboard/
    ├── Queries/             # GetAdminDashboardQuery, GetInstructorDashboardQuery, ...
    └── DTOs/                # DashboardStatsDto, ...
```

### Handler Convention

Each `Command` or `Query` has a corresponding **Handler** class in the same folder:

```csharp
// Identity/Commands/LoginCommand.cs
public sealed record LoginCommand(string Email, string Password) : ICommand<TokenDto>;

// Identity/Commands/LoginCommandHandler.cs
public sealed class LoginCommandHandler : ICommandHandler<LoginCommand, TokenDto>
{
    public async Task<Result<TokenDto>> Handle(LoginCommand command, CancellationToken ct) { ... }
}
```

No MediatR — handlers are resolved directly via DI. See [ADR-003](06-decisions.md#adr-003).

---

## 4. Key Abstractions

All abstractions live in `Eleven.Application/Common/Interfaces/` or in a feature's `Interfaces/` subfolder (for repository interfaces). Infrastructure provides the implementations.

### 4.1 `ICurrentUserService`

```csharp
public interface ICurrentUserService
{
    Guid? UserId { get; }
    string? Email { get; }
    IReadOnlyList<string> Roles { get; }
    IReadOnlyList<string> Permissions { get; }
    bool IsAuthenticated { get; }
}
```

Implemented in `Eleven.Infrastructure` via `HttpContextAccessor` + JWT claims parsing.

---

### 4.2 `IDateTimeProvider`

```csharp
public interface IDateTimeProvider
{
    DateTime UtcNow { get; }
    DateOnly Today { get; }
}
```

Eliminates `DateTime.UtcNow` calls in business logic, enabling deterministic unit tests.

---

### 4.3 `IFileStorage`

```csharp
public interface IFileStorage
{
    Task<string> SaveAsync(
        Stream stream,
        string originalFileName,
        string contentType,
        string folder,
        CancellationToken cancellationToken = default);

    Task<Stream> OpenReadAsync(string key, CancellationToken cancellationToken = default);

    Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default);

    Task DeleteAsync(string key, CancellationToken cancellationToken = default);
}
```

V1: `LocalFileStorage` writes to a configured root directory (`FileStorageOptions` in `appsettings.json`).
- **Key format**: `{folder}/{guid}{ext}`. The original file name is never used on disk.
- **Security**: Extension allowlist, max file size enforcement, and path traversal protection (`..`, `\`, rooted paths).
- Future: swap to `AzureBlobFileStorage` or `S3FileStorage` without touching Application code. See [ADR-010](06-decisions.md#adr-010).

---

### 4.4 `IPaymentGateway`

```csharp
public interface IPaymentGateway
{
    Task<CheckoutSessionDto> InitiateCheckoutAsync(
        Guid enrollmentId, decimal amount, string currency,
        string successUrl, string cancelUrl, CancellationToken ct = default);

    Task<PaymentWebhookResult> HandleWebhookAsync(
        string payload, string signature, CancellationToken ct = default);
}
```

V1: `NoOpPaymentGateway` — cash payments are managed in the domain as a `CashPayment` entity. See [ADR-009](06-decisions.md#adr-009).

---

### 4.5 `ILiveSessionProvider`

```csharp
public interface ILiveSessionProvider
{
    Task<LiveSessionDto> CreateSessionAsync(
        Guid sessionId, string title, DateTime scheduledAt,
        IEnumerable<string> hostEmails, CancellationToken ct = default);

    Task<string> GetJoinUrlAsync(
        Guid sessionId, Guid userId, CancellationToken ct = default);
}
```

V1: `NoOpLiveSessionProvider` returns placeholder data. See Section 8 for the Google Meet plugin point.

---

### 4.6 `INotificationSender`

```csharp
public interface INotificationSender
{
    Task SendAsync(Notification notification, CancellationToken ct = default);
}
```

Backed by in-app DB notifications (v1). Email notifications delegated to `IEmailService`.

---

### 4.7 `IEmailService`

```csharp
public interface IEmailService
{
    Task SendAsync(string to, string subject, string htmlBody,
        CancellationToken ct = default);

    Task SendTemplatedAsync(string to, string templateKey,
        object model, CancellationToken ct = default);
}
```

V1: `SmtpEmailService` using MailKit. Template rendering via Razor/Scriban.

---

### 4.8 `IUnitOfWork` *(optional)*

```csharp
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
```

> **Discussion:** With EF Core, `DbContext` itself is a Unit of Work. Wrapping it adds an indirection layer that complicates testing minimally. The team may choose to inject `AppDbContext` directly in handlers (via an `IAppDbContext` interface for testability) rather than using a separate `IUnitOfWork`. If cross-aggregate transactions become common, revisit. For now, `IUnitOfWork` is available but usage is at handler discretion.

---

## 5. Patterns Used

### 5.1 Result Pattern

```csharp
public class Result<T>
{
    public bool IsSuccess { get; }
    public T? Value { get; }
    public Error? Error { get; }

    public static Result<T> Success(T value) => new(true, value, null);
    public static Result<T> Failure(Error error) => new(false, default, error);
}

public sealed record Error(string Code, string Message, ErrorType Type = ErrorType.Failure);

public enum ErrorType { Failure, Validation, NotFound, Conflict, Unauthorized, Forbidden }
```

Handlers return `Result<T>` instead of throwing for **expected** failures (validation errors, not-found, business rule violations). Unexpected failures (database down, null ref) still throw and are caught by global middleware.

---

### 5.2 Global Exception Middleware → ProblemDetails (RFC 7807)

```
GlobalExceptionMiddleware
  ├── ValidationException      → 422 Unprocessable Entity  (errors array)
  ├── NotFoundException        → 404 Not Found
  ├── ConflictException        → 409 Conflict
  ├── UnauthorizedException    → 401 Unauthorized
  ├── ForbiddenException       → 403 Forbidden
  └── Exception (unhandled)    → 500 Internal Server Error (no stack trace in prod)
```

All error responses conform to RFC 7807 `ProblemDetails`:

```json
{
  "type": "https://eleven.academy/errors/not-found",
  "title": "Resource Not Found",
  "status": 404,
  "detail": "Course with id 'abc-123' was not found.",
  "instance": "/api/v1/courses/abc-123",
  "traceId": "00-4bf92f3577b34da6..."
}
```

---

### 5.3 FluentValidation Pipeline Behavior

A `ValidationBehavior<TCommand, TResult>` wraps handler execution:

```
Dispatcher.Dispatch(command)
  → ValidationBehavior validates command with FluentValidation
      → if invalid: throw ValidationException (middleware returns 422)
      → if valid: call handler
```

All `AbstractValidator<TCommand>` classes are auto-registered on startup.

---

### 5.4 Feature-Based Application Services (No MediatR)

Each feature registers its handlers directly:

```csharp
// Registration (in Eleven.Application DI extension)
services.AddScoped<LoginCommandHandler>();
services.AddScoped<RegisterCommandHandler>();
// ...

// Dispatching (via thin ICommandDispatcher / IQueryDispatcher)
public interface ICommandDispatcher
{
    Task<Result<TResult>> Dispatch<TResult>(ICommand<TResult> command, CancellationToken ct);
}
```

See [ADR-003](06-decisions.md#adr-003) for rationale.

---

### 5.5 Mapping — Mapperly (no AutoMapper)

[Mapperly](https://github.com/riok/mapperly) (Apache 2.0) generates mapping code at **compile time** via source generators — zero runtime reflection overhead.

```csharp
[Mapper]
public partial class CourseMapper
{
    public partial CourseDto ToDto(Course course);
    public partial Course ToEntity(CreateCourseCommand command);
}
```

See [ADR-004](06-decisions.md#adr-004).

---

### 5.6 Soft Delete

```csharp
public interface ISoftDeletable
{
    bool IsDeleted { get; }
    DateTime? DeletedAt { get; }
    Guid? DeletedBy { get; }
}
```

EF Core global query filter on all `ISoftDeletable` entity types:

```csharp
modelBuilder.Entity<T>().HasQueryFilter(e => !e.IsDeleted);
```

Admin queries bypass the filter with `.IgnoreQueryFilters()` where needed. See [ADR-011](06-decisions.md#adr-011).

---

### 5.7 Audit Log

```csharp
public interface IAuditable
{
    DateTime CreatedAt { get; }
    Guid CreatedBy { get; }
    DateTime? LastModifiedAt { get; }
    Guid? LastModifiedBy { get; }
}
```

Implemented via an EF Core `SaveChangesInterceptor` that inspects `ChangeTracker` on every save. See [ADR-012](06-decisions.md#adr-012).

---

### 5.8 Pagination

```csharp
public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int TotalCount,
    int Page,
    int PageSize)
{
    public int TotalPages => (int)Math.Ceiling((double)TotalCount / PageSize);
    public bool HasNextPage => Page < TotalPages;
    public bool HasPreviousPage => Page > 1;
}
```

---

## 6. Request Flow

```mermaid
sequenceDiagram
    participant Client
    participant Middleware as API Middleware<br/>(Auth · Logging · Exception)
    participant Controller
    participant Dispatcher as ICommandDispatcher<br/>/ IQueryDispatcher
    participant Validation as ValidationBehavior<br/>(FluentValidation)
    participant Handler as Application Handler
    participant Domain as Domain Layer<br/>(Entities · Aggregates)
    participant Infra as Infrastructure<br/>(EF Core · External Services)
    participant DB as SQL Server

    Client->>Middleware: HTTP Request (Bearer JWT)
    Middleware->>Middleware: Authenticate & Authorize
    Middleware->>Middleware: Log request (correlation ID)
    Middleware->>Controller: Proceed (ClaimsPrincipal set)

    Controller->>Dispatcher: Dispatch(command/query)
    Dispatcher->>Validation: Validate command
    alt Validation fails
        Validation-->>Middleware: throw ValidationException
        Middleware-->>Client: 422 ProblemDetails
    end
    Validation->>Handler: Valid — call Handle()

    Handler->>Infra: Load aggregate via repository
    Infra->>DB: SELECT ...
    DB-->>Infra: Rows
    Infra-->>Handler: Domain entity/aggregate

    Handler->>Domain: Call domain method (enforce invariants)
    Domain-->>Handler: Updated state / domain events

    Handler->>Infra: SaveChangesAsync()
    Infra->>DB: INSERT / UPDATE
    DB-->>Infra: OK
    Infra-->>Handler: Done

    Handler-->>Dispatcher: Result<TResult>.Success(dto)
    Dispatcher-->>Controller: Result
    Controller-->>Client: 200 OK (JSON)
```

---

## 7. Infrastructure Implementations

| Abstraction | V1 Implementation | Notes |
|---|---|---|
| `DbContext` | `AppDbContext` (EF Core + SQL Server) | SQL Server 2022; migrations in `Eleven.Infrastructure/Migrations/` |
| Identity | ASP.NET Core Identity + `AppDbContext` | Users, roles, claims in Identity tables |
| JWT | `JwtTokenService` | Access: 15 min · Refresh: 7 days (rotating, stored in DB) |
| `IFileStorage` | `LocalDiskFileStorage` | Root path from `appsettings.json`; interface ready for Azure Blob / S3 |
| `IEmailService` | `SmtpEmailService` (MailKit) | SMTP settings from config; dev uses Mailpit |
| `ILiveSessionProvider` | `NoOpLiveSessionProvider` | Returns placeholder data; see §8 for Google Meet plugin point |
| `IPaymentGateway` | `NoOpPaymentGateway` | Cash payments handled by `CashPayment` domain entity; see ADR-009 |

### JWT Token Strategy

```
Access Token  ──► 15 minutes · stateless · contains userId, roles, permissions
Refresh Token ──► 7 days · opaque · stored in DB (hashed) · single-use rotating
                                    ↑
                         On refresh: old token invalidated, new pair issued
```

Token family tracking prevents refresh-token reuse attacks. Compromised refresh token detected → entire family revoked.

#### Token Lifetime & Propagation of Permissions
Role and permission changes take effect within the access-token lifetime (up to 15 minutes) or immediately upon token refresh. Rather than querying the database on every authenticated HTTP request (which would eliminate the performance advantages of stateless JWTs), role/permission changes propagate naturally when the client refreshes its access token. For critical security events—specifically user deactivation or deletion—active refresh tokens are revoked immediately, and the JWT token validation handler checks an in-memory cache (`IMemoryCache`, 30s TTL) to reject deactivated or deleted accounts within seconds.

---

## 8. Future Live Sessions Plugin Point

When the team is ready to integrate Google Meet (or Zoom, Teams, etc.), the change is **isolated to Infrastructure** with zero Application or Domain changes:

### Step-by-Step Integration

**1. Implement `ILiveSessionProvider`** in a new sub-folder:

```
Eleven.Infrastructure/
└── LiveSession/
    ├── GoogleMeet/
    │   ├── GoogleMeetLiveSessionProvider.cs   ← implements ILiveSessionProvider
    │   └── GoogleMeetOptions.cs
    └── NoOp/
        └── NoOpLiveSessionProvider.cs         ← current v1
```

**2. Register based on config flag:**

```json
// appsettings.json
{
  "LiveSession": {
    "Provider": "GoogleMeet",  // "NoOp" | "GoogleMeet" | "Zoom"
    "GoogleMeet": {
      "ServiceAccountKeyPath": "...",
      "CalendarId": "..."
    }
  }
}
```

```csharp
// Infrastructure DI extension
var provider = config["LiveSession:Provider"];
if (provider == "GoogleMeet")
    services.AddScoped<ILiveSessionProvider, GoogleMeetLiveSessionProvider>();
else
    services.AddScoped<ILiveSessionProvider, NoOpLiveSessionProvider>();
```

**3. Domain entity already has the fields — no migration needed at integration time:**

```csharp
// Domain/Entities/Session.cs (already present)
public string? MeetingProvider { get; private set; }   // "GoogleMeet", "Zoom", etc.
public string? MeetingUrl { get; private set; }
public string? ExternalEventId { get; private set; }   // Google Calendar event ID
```

**4. Recording entity already has the fields:**

```csharp
// Domain/Entities/Recording.cs (already present)
public string? StorageKey { get; private set; }       // Path in IFileStorage
public TimeSpan? Duration { get; private set; }
public RecordingStatus Status { get; private set; }   // Pending | Processing | Available | Failed
public RecordingVisibility Visibility { get; private set; } // Public | EnrolledOnly | Instructors
```

---

## 9. API Conventions

### Versioning

All routes are prefixed: `/api/v1/`

### Authentication

```
Authorization: Bearer <access_token>
```

### Pagination

Query parameters:

| Param | Default | Description |
|---|---|---|
| `page` | `1` | 1-based page number |
| `pageSize` | `20` | Items per page (max: 100) |
| `search` | — | Full-text search term |
| `sortBy` | `createdAt` | Field name to sort by |
| `sortDesc` | `false` | Descending sort flag |

### Bilingual Support & Translated Entity Pattern

```
?lang=ar                     ← Query param (highest priority)
Accept-Language: ar          ← Header (secondary)
Default: ar                  ← Fallback if neither provided
```

#### Translated Entity Pattern

For all localized entities (Site Settings, Testimonials, FAQ, and later Courses/Instructors):
1. **Parent Entity**: Contains identity (`Id`), non-localized metadata (e.g. `DisplayOrder`, `IsPublished`, `CreatedAt`), and a collection `Translations`.
2. **Translation Entity**: Implements `ITranslation` with `LanguageCode` (`ar` or `en`), localized textual fields, and a FK to the parent.
3. **Database Constraints**: Composite unique index on `(ParentEntityId, LanguageCode)` and foreign key cascade deletion.
4. **Validation & Fallback**: Arabic (`ar`) is mandatory on create/update; English (`en`) is optional and falls back to Arabic content if omitted or whitespace.
5. **Resolution**: `Translations.GetTranslation(lang)` checks: requested language → Arabic (`ar`) fallback → first available translation.

### Response Envelopes

**List response:**
```json
{
  "data": [ { ... }, { ... } ],
  "meta": {
    "page": 1,
    "pageSize": 20,
    "totalCount": 143,
    "totalPages": 8,
    "hasNextPage": true,
    "hasPreviousPage": false
  }
}
```

**Single item response:** — direct object, no envelope:
```json
{
  "id": "...",
  "title": "...",
  ...
}
```

**Error response (RFC 7807 ProblemDetails):**
```json
{
  "type": "https://eleven.academy/errors/validation",
  "title": "Validation Failed",
  "status": 422,
  "detail": "One or more validation errors occurred.",
  "instance": "/api/v1/courses",
  "traceId": "00-4bf92f3577b34da6a3ce929d0f004715-05d1dc4338b68d03-00",
  "errors": {
    "title": [ "Title is required." ],
    "price": [ "Price must be greater than zero." ]
  }
}
```

### HTTP Status Code Conventions

| Scenario | Status |
|---|---|
| Successful read | `200 OK` |
| Successful create | `201 Created` + `Location` header |
| Successful update | `200 OK` |
| Successful delete | `204 No Content` |
| Validation failure | `422 Unprocessable Entity` |
| Authentication required | `401 Unauthorized` |
| Insufficient permissions | `403 Forbidden` |
| Resource not found | `404 Not Found` |
| Business rule conflict | `409 Conflict` |
| Server error | `500 Internal Server Error` |

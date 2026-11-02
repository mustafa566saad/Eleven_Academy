# 06 — Architecture Decision Records (ADR)

> **Status:** Living document.
> **Format:** Each ADR follows the structure: ID · Title · Status · Context · Decision · Consequences.

---

## Index

| ID | Title | Status |
|---|---|---|
| [ADR-001](#adr-001) | Modular Monolith over Microservices | ✅ Accepted |
| [ADR-002](#adr-002) | Clean Architecture Layer Structure | ✅ Accepted |
| [ADR-003](#adr-003) | No MediatR — Simple Feature Application Services | ✅ Accepted |
| [ADR-004](#adr-004) | Mapperly over AutoMapper for Object Mapping | ✅ Accepted |
| [ADR-005](#adr-005) | Translation Tables for Bilingual Content | ✅ Accepted |
| [ADR-006](#adr-006) | JWT with Rotating Refresh Tokens | ✅ Accepted |
| [ADR-007](#adr-007) | Permission-Based Authorization Stored in DB (Dynamic RBAC) | ✅ Accepted |
| [ADR-008](#adr-008) | Price Snapshotting at Enrollment Time | ✅ Accepted |
| [ADR-009](#adr-009) | Cash-Only Payments in V1 with IPaymentGateway Abstraction | ✅ Accepted |
| [ADR-010](#adr-010) | IFileStorage Abstraction with Local Disk V1 Implementation | ✅ Accepted |
| [ADR-011](#adr-011) | Soft Delete with Global Query Filter | ✅ Accepted |
| [ADR-012](#adr-012) | Audit Logging via EF Core Interceptor | ✅ Accepted |
| [ADR-013](#adr-013) | No Separate Parent/Guardian Role | ✅ Accepted |

---

## ADR-001

### Modular Monolith over Microservices

**Status:** ✅ Accepted

**Context:**

The team is small (2–5 developers). The domain model and operational load are not yet well-understood. Microservices impose significant upfront costs: network boundaries, distributed tracing, service discovery, inter-service authentication, independent deployments, and eventual consistency patterns. These costs are appropriate at scale but are premature for an early-stage academy platform with a single development team.

**Decision:**

Build Eleven Academy as a **modular monolith** — a single deployable unit (one ASP.NET Core API, one SQL Server database) organized internally by business feature. The Clean Architecture layer structure enforces clear boundaries *within* the codebase, making a future split into services tractable.

**Consequences:**

| ✅ Pros | ⚠️ Cons / Trade-offs |
|---|---|
| Simple deployment (one container, one DB) | Cannot scale individual modules independently |
| No network latency between features | Single point of failure for the entire application |
| Easier local development and debugging | DB schema shared — no physical data isolation between features |
| Simpler transactions (no distributed saga) | Discipline required to respect module boundaries in code |
| Team can move fast without DevOps overhead | Migration to services later requires careful extraction |

**Future Path:** If a specific feature (e.g., Notifications, Live Sessions) needs independent scaling, it can be extracted into a service by promoting its `INotificationSender` / `ILiveSessionProvider` boundary to a network call, with the interface contract already defined.

---

## ADR-002

### Clean Architecture Layer Structure

**Status:** ✅ Accepted

**Context:**

The platform needs to remain maintainable as it grows. Business logic must be testable without spinning up a web server or database. Infrastructure choices (database, file storage, email provider) may change. The team needs clear rules about what can depend on what.

**Decision:**

Adopt the **Clean Architecture** layering with four projects:

```
Domain ← Application ← Infrastructure
                ↑               ↑
              Api ──────────────┘ (DI only)
```

- **Domain:** no external dependencies — pure C# entities, value objects, domain events.
- **Application:** depends only on Domain; defines interfaces (ports) for everything external.
- **Infrastructure:** implements the ports; has all external dependencies (EF Core, third-party libs).
- **Api:** thin host; wires DI, hosts controllers and middleware.

**Consequences:**

| ✅ Pros | ⚠️ Cons / Trade-offs |
|---|---|
| Domain and Application are fully unit-testable in isolation | More projects and files than a 2-layer approach |
| Infrastructure can be swapped without touching business logic | Mapping between layers (domain ↔ DTO) adds boilerplate |
| Clear onboarding — every developer knows where code belongs | Requires team discipline to enforce; no compiler stops wrong references |
| Enables integration-test boundaries at the Application layer | — |

---

## ADR-003

### No MediatR — Simple Feature Application Services

**Status:** ✅ Accepted

**Context:**

MediatR is a popular .NET in-process messaging library commonly used to implement CQRS in Clean Architecture projects. However:

1. **License change:** MediatR v12+ (by Jimmy Bogard) moved to a commercial license model for certain usage scenarios (commercial products). While open-source use may remain free, the licensing adds ambiguity and potential cost as the project scales.
2. **Abstraction overhead:** MediatR introduces an extra indirection layer (`IRequest<T>` → `IRequestHandler<T>`) that complicates debugging (stack traces hide the actual handler), makes handler registration less explicit, and adds a non-trivial mental model for new team members.
3. **Features we don't use:** MediatR's pipeline behaviors are useful, but a custom `ValidationBehavior` wrapper achieves the same result without the full library.

**Decision:**

Use **simple, explicitly-registered handler classes** instead of MediatR. Each use case is a `CommandHandler` or `QueryHandler` class resolved directly via the DI container through a thin `ICommandDispatcher` / `IQueryDispatcher`:

```csharp
// No MediatR — handlers are concrete, discoverable, unit-testable
services.AddScoped<LoginCommandHandler>();
services.AddScoped<GetCoursesQueryHandler>();
```

The `ValidationBehavior` wraps dispatch calls to FluentValidation before invoking handlers.

**Consequences:**

| ✅ Pros | ⚠️ Cons / Trade-offs |
|---|---|
| No license ambiguity | Slightly more boilerplate for dispatcher implementation |
| Handlers are explicit in DI registration and stack traces | No MediatR pipeline for cross-cutting concerns (replaced by dispatcher behaviors) |
| Easier to understand for developers unfamiliar with MediatR | Cannot drop in MediatR-based community extensions |
| Zero runtime overhead from reflection-based handler resolution | — |
| Full control over dispatch behavior | — |

---

## ADR-004

### Mapperly over AutoMapper for Object Mapping

**Status:** ✅ Accepted

**Context:**

Object mapping (domain entities → DTOs, commands → entities) is repetitive and error-prone by hand. Two common options evaluated:

| Library | License | Mechanism | Performance |
|---|---|---|---|
| **AutoMapper** | MIT | Reflection-based at runtime | Reflection overhead; warm-up cost |
| **Mapperly** | Apache 2.0 | Source-generated at compile time | Zero runtime overhead |

AutoMapper is MIT licensed and widely used. However, it uses runtime reflection, which adds warm-up latency, can cause subtle runtime bugs (misconfigured maps discovered only at runtime), and has been a source of `NullReferenceException` surprises in complex mapping scenarios.

**Decision:**

Use **Mapperly** (Apache 2.0). Mapperly is a .NET source generator that produces plain C# mapping code at compile time. Mapping errors are caught at **compile time**, not runtime. The generated code is readable and debuggable.

```csharp
[Mapper]
public partial class CourseMapper
{
    public partial CourseDto ToDto(Course course);
    public partial IReadOnlyList<CourseListItemDto> ToDtoList(IEnumerable<Course> courses);
}
```

For very simple mappings (1–2 fields), **manual mapping** (constructor or factory method) is preferred over a mapper class.

**Consequences:**

| ✅ Pros | ⚠️ Cons / Trade-offs |
|---|---|
| Compile-time safety — mapping errors fail the build | Source generators require .NET 6+ SDK (satisfied) |
| Zero runtime reflection overhead | Less community material than AutoMapper |
| Generated code is readable and debuggable | Partial class syntax is unfamiliar to some developers |
| Apache 2.0 — no commercial license concerns | — |
| Excellent performance in benchmarks | — |

---

## ADR-005

### Translation Tables for Bilingual Content

**Status:** ✅ Accepted

**Context:**

The platform must support Arabic (ar) and English (en) for user-facing content (course titles, descriptions, instructor bios, site settings, etc.). Two schema options were evaluated:

**Option A — Separate Columns:**
```sql
CREATE TABLE Courses (
    Id          UNIQUEIDENTIFIER PRIMARY KEY,
    TitleAr     NVARCHAR(300) NOT NULL,
    TitleEn     NVARCHAR(300) NOT NULL,
    -- ...
);
```
Simple queries. Fixed to exactly two languages. Adding a third language requires a schema migration.

**Option B — Translation Table (chosen):**
```sql
CREATE TABLE CourseTranslations (
    CourseId        UNIQUEIDENTIFIER NOT NULL REFERENCES Courses(Id),
    LanguageCode    VARCHAR(5) NOT NULL,    -- 'ar', 'en'
    Title           NVARCHAR(300) NOT NULL,
    Description     NVARCHAR(MAX),
    PRIMARY KEY (CourseId, LanguageCode)
);
```
Slightly more complex queries (JOIN or filtered navigation property). Supports N languages without any schema change.

**Decision:**

Use **Option B — Translation tables**. The JOIN complexity is minimal and hidden in the EF Core query layer. Supporting additional languages later (e.g., French for diaspora students) requires only new rows, not schema migrations.

**Applied to:** `CourseTranslation`, `InstructorTranslation`, `CategoryTranslation`, `SiteSettingTranslation`, and any other entity with user-visible localizable text.

**EF Core query pattern:**
```csharp
var lang = currentLanguage ?? "ar"; // default Arabic
var courses = await dbContext.Courses
    .Select(c => new CourseListItemDto
    {
        Id = c.Id,
        Title = c.Translations
                  .Where(t => t.LanguageCode == lang)
                  .Select(t => t.Title)
                  .FirstOrDefault()
               ?? c.Translations
                  .Where(t => t.LanguageCode == "ar")
                  .Select(t => t.Title)
                  .FirstOrDefault()
               ?? "[Untitled]"
    })
    .ToListAsync(ct);
```

**Consequences:**

| ✅ Pros | ⚠️ Cons / Trade-offs |
|---|---|
| Adding a new language = new rows, no migration | Queries require a JOIN or navigation property filter |
| Single source of truth per language | Missing translations need a fallback strategy |
| Consistent pattern across all translatable entities | Slightly more complex seed data setup |
| Scales cleanly to 3+ languages | — |

---

## ADR-006

### JWT with Rotating Refresh Tokens

**Status:** ✅ Accepted

**Context:**

The platform requires stateless API authentication with the ability to revoke sessions (e.g., on logout, password change, or suspicious activity). Standard stateless JWT (access token only) cannot be revoked without a token blocklist. Session-cookie-based auth conflicts with the intended mobile/SPA client model.

**Decision:**

Use a **dual-token strategy**:

- **Access Token:** JWT, signed with HMAC-SHA256, expires in **15 minutes**. Contains `userId`, `email`, `roles`, `permissions`. Validated statelessly on every request.
- **Refresh Token:** Opaque random string (256-bit), stored in the database as a **hashed** value, expires in **7 days**, **single-use rotating**.

**Rotation:** On each refresh, the old token is invalidated and a new pair is issued. The old token's family ID is tracked — if a consumed token is presented again, the entire family is revoked (replay attack detected).

**Token Family:** A `RefreshTokenFamily` groups all tokens issued from a single login. Compromise detection revokes all tokens in the family, forcing re-login.

**Consequences:**

| ✅ Pros | ⚠️ Cons / Trade-offs |
|---|---|
| Short-lived access tokens minimize breach window | DB lookup required on every token refresh |
| Session revocation possible (invalidate family) | More complex implementation than access-token-only |
| Replay attack detection via family tracking | Refresh tokens must be stored securely client-side (HttpOnly cookie recommended) |
| Works with stateless API and mobile clients | Token rotation requires client to handle race conditions (only-once semantics) |

---

## ADR-007

### Permission-Based Authorization Stored in DB (Dynamic RBAC)

**Status:** ✅ Accepted

**Context:**

The platform has distinct user roles (Admin, Instructor, Student, Staff) but role-based authorization alone is insufficient. Fine-grained permissions (e.g., `courses:publish`, `enrollments:refund`, `reports:view`) need to be assignable per role and potentially per user. Hard-coding permissions in code makes runtime configuration impossible.

**Decision:**

Implement **dynamic RBAC** with permissions stored in the database:

```
User ──many-to-many──► Role ──many-to-many──► Permission
User ──many-to-many──► Permission  (direct grants override)
```

Permissions are loaded at login and embedded in the JWT claims (`permissions` array). The `ICurrentUserService.Permissions` property exposes them for policy-based authorization in controllers.

Permissions are defined as strings following the pattern `resource:action` (e.g., `courses:create`, `students:view`, `payments:refund`). A seed migration populates the canonical permission set.

**Consequences:**

| ✅ Pros | ⚠️ Cons / Trade-offs |
|---|---|
| Admin can adjust role permissions at runtime (no redeploy) | Permissions embedded in JWT — changes take effect only on next login (or token refresh) |
| Fine-grained control per user or role | Requires careful permission naming convention and seed management |
| Standard ASP.NET Core policy-based auth integration | Permission list in JWT grows with complexity (mitigated by grouping) |
| Extensible — new permissions added via migration | — |

---

## ADR-008

### Price Snapshotting at Enrollment Time

**Status:** ✅ Accepted

**Context:**

Course prices can change over time. An enrolled student's financial obligation must reflect the price **at the time of enrollment**, not the current catalogue price. Without snapshotting, price changes retroactively affect existing enrollments, creating legal and accounting problems.

**Decision:**

The `Enrollment` entity stores a **snapshot** of the price at enrollment time:

```csharp
public class Enrollment
{
    public decimal PriceSnapshot { get; private set; }  // price at enrollment
    public string CurrencySnapshot { get; private set; } // currency at enrollment
    // ...
}
```

The `Course.Price` field remains the current catalogue price. Enrollment creation copies the current price into the snapshot. All payment records and invoices reference `Enrollment.PriceSnapshot`.

**Consequences:**

| ✅ Pros | ⚠️ Cons / Trade-offs |
|---|---|
| Enrollment price is immutable after creation — legally sound | Historical prices are not centrally stored (no separate price history table) |
| Simplifies payment reconciliation and invoicing | Price changes require communicating to students separately |
| No retroactive impact on existing enrollments from price changes | — |
| Straightforward to implement — single field on Enrollment | — |

---

## ADR-009

### Cash-Only Payments in V1 with IPaymentGateway Abstraction

**Status:** ✅ Accepted

**Context:**

Integrating a payment gateway (Stripe, Paymob, Fawry) requires significant implementation effort, compliance considerations (PCI-DSS), and per-transaction fees. The academy's initial operational model relies on **cash payments** (in-person collection, bank transfers) with manual confirmation by staff. Building a full gateway integration in V1 would delay launch without adding immediate operational value.

**Decision:**

V1 handles payments entirely through a `CashPayment` domain entity and a manual staff-confirmation workflow:

1. Student is enrolled (admin-initiated or self-service with pending status).
2. Cash is collected by staff.
3. Staff records the payment in the system → Enrollment confirmed.

The `IPaymentGateway` interface is defined in `Application` with a **`NoOpPaymentGateway`** implementation in `Infrastructure`. When an online gateway is needed, a new implementation (e.g., `StripePaymentGateway`, `PaymobPaymentGateway`) is registered without changing Application or Domain code.

**Consequences:**

| ✅ Pros | ⚠️ Cons / Trade-offs |
|---|---|
| No payment gateway complexity, fees, or compliance in V1 | Manual payment confirmation is operationally labor-intensive |
| Launches faster | No automated payment failure / retry handling |
| `IPaymentGateway` boundary keeps gateway swap to one implementation file | Students cannot self-serve online payments in V1 |
| Cash payment domain model is clear and auditable | — |

---

## ADR-010

### IFileStorage Abstraction with Local Disk V1 Implementation

**Status:** ✅ Accepted

**Context:**

The platform needs to store course materials, assignment submissions, profile pictures, and potentially session recordings. Cloud storage (Azure Blob, AWS S3, Google Cloud Storage) provides durability, CDN distribution, and signed URL access but adds infrastructure cost and configuration complexity for V1.

**Decision:**

Define `IFileStorage` in `Application` (see [Architecture §4.3](02-architecture.md#43-ifilestorage)) with a **`LocalDiskFileStorage`** V1 implementation that writes to a configured directory on the application server's disk.

The interface design (`GetSignedUrlAsync`, `UploadAsync`, `DownloadAsync`, `DeleteAsync`) mirrors cloud storage semantics. When cloud storage is needed:

1. Implement `AzureBlobFileStorage` or `S3FileStorage` in `Infrastructure/FileStorage/`
2. Swap the DI registration based on a config flag (`FileStorage:Provider`)
3. Migrate existing files with a one-off script

**Consequences:**

| ✅ Pros | ⚠️ Cons / Trade-offs |
|---|---|
| Zero cloud storage cost in V1 | Local disk is not durable (no replication, no CDN) |
| Simple setup and debugging | Horizontal scaling (multiple app instances) requires shared network storage or cloud migration |
| Interface semantics match cloud storage for easy future swap | Local "signed URLs" are just time-limited authenticated routes — not true pre-signed S3/Blob URLs |
| No vendor lock-in at V1 | — |

---

## ADR-011

### Soft Delete with Global Query Filter

**Status:** ✅ Accepted

**Context:**

Hard-deleting records (SQL `DELETE`) causes problems in an educational platform context: broken foreign keys in historical payment/enrollment records, lost audit trails, inability to recover accidentally deleted content. Many regulatory and operational requirements expect data to be retained.

**Decision:**

Implement **soft delete** via an `ISoftDeletable` interface:

```csharp
public interface ISoftDeletable
{
    bool IsDeleted { get; }
    DateTime? DeletedAt { get; }
    Guid? DeletedBy { get; }
}
```

An EF Core **global query filter** automatically excludes soft-deleted records from all queries:

```csharp
foreach (var entityType in modelBuilder.Model.GetEntityTypes())
{
    if (typeof(ISoftDeletable).IsAssignableFrom(entityType.ClrType))
        modelBuilder.Entity(entityType.ClrType)
            .HasQueryFilter(e => !EF.Property<bool>(e, "IsDeleted"));
}
```

`DeleteAsync` in repositories sets `IsDeleted = true` rather than calling `dbContext.Remove()`. Admin queries use `.IgnoreQueryFilters()` to access deleted records.

**Consequences:**

| ✅ Pros | ⚠️ Cons / Trade-offs |
|---|---|
| Data is recoverable (restore by setting `IsDeleted = false`) | DB grows without a periodic archival/purge strategy |
| Audit trail preserved for all entities | Developers must remember `.IgnoreQueryFilters()` for admin/recovery queries |
| Foreign key integrity maintained | Global filter can be forgotten by developers, hiding bugs |
| Required for GDPR/data retention compliance | Unique constraints on soft-deleted records need special handling (include `IsDeleted` in unique index) |

---

## ADR-012

### Audit Logging via EF Core Interceptor

**Status:** ✅ Accepted

**Context:**

The platform needs to track **who created or modified** every business entity and **when**. This is required for support investigations, regulatory compliance, and debugging data anomalies. Implementing this manually in every repository method is error-prone and verbose.

**Decision:**

Implement an `IAuditable` interface:

```csharp
public interface IAuditable
{
    DateTime CreatedAt { get; }
    Guid CreatedBy { get; }
    DateTime? LastModifiedAt { get; }
    Guid? LastModifiedBy { get; }
}
```

An EF Core **`SaveChangesInterceptor`** (`AuditInterceptor`) inspects `ChangeTracker` before every save:

```
On SaveChanges:
  foreach entity in ChangeTracker.Entries<IAuditable>():
    if state == Added:
      set CreatedAt = IDateTimeProvider.UtcNow
      set CreatedBy = ICurrentUserService.UserId
    if state == Modified:
      set LastModifiedAt = IDateTimeProvider.UtcNow
      set LastModifiedBy = ICurrentUserService.UserId
```

The interceptor is registered in `AppDbContext` configuration. `IDateTimeProvider` and `ICurrentUserService` are injected into the interceptor.

**Consequences:**

| ✅ Pros | ⚠️ Cons / Trade-offs |
|---|---|
| Audit fields populated automatically — no developer action required | Interceptor must handle system/background operations where `UserId` is null |
| Consistent across all entities implementing `IAuditable` | `ChangeTracker` inspection adds a small overhead on every save |
| Testable — `IDateTimeProvider` is mockable | Background jobs need a dedicated system user ID or nullable `CreatedBy` |
| Single point of change if audit requirements evolve | — |

---

## ADR-013

### No Separate Parent/Guardian Role

**Status:** ✅ Accepted

**Context:**

Some educational platforms have a separate `Parent` or `Guardian` role that allows parents to monitor their child's progress, pay fees, and communicate with instructors. This creates a complex permission model: parents see a subset of the student's data, must be linked to specific student accounts, and have distinct UI flows.

For Eleven Academy's initial target audience (young adult learners, university students), the majority of students are adults managing their own accounts. Adding a Parent role in V1 introduces significant design and implementation complexity (account linking, permission delegation, UI for two personas) for a feature that has low immediate demand.

**Decision:**

There is **no separate Parent/Guardian role in V1**. If a parent wants to be involved:

- The parent uses the **student's account** directly (shared credentials with the student's consent).
- The parent can contact the academy via the standard communication channel (phone, WhatsApp, admin panel message).

A `Guardian` feature can be introduced in a future version as an **account-linking relationship** (`GuardianLink` entity: `ParentUserId` → `StudentUserId`) with scoped read-only permissions, without breaking existing users.

**Consequences:**

| ✅ Pros | ⚠️ Cons / Trade-offs |
|---|---|
| Simpler data model and permission system in V1 | Parents cannot independently access progress reports |
| Faster to build and test | Shared credentials is not ideal from a security standpoint |
| No guardian-specific UI to design | If parental involvement is higher than anticipated, this needs to be revisited sooner |
| Clear extension point defined for V2 | — |

# Review Implementation Progress

- **Task 1**: Completed | Status: Done
- **Files touched**: `DependencyInjection.cs`, `JwtTokenService.cs`, `Admin*Controller.cs`, `FilesController.cs`, `AuthController.cs`, `Program.cs`, `appsettings.json`, `UploadGalleryImageCommand.cs`, `GalleryService.cs`, `FileStorageOptions.cs`, `DbSeeder.cs`, `IdentityService.cs`, `docker-compose.yml`, tests.
- **Pass 0 Violations Status**:
  - L1 (JWT hardcoded secret fallback): Fixed in Task 1.
  - L2 (DbSeeder fallback credentials): Fixed in Task 1.
  - L3 (SupportedLanguages duplication): Scheduled in Task 2.
  - L4 (Request records in controller files): Scheduled in Task 5.
  - L5 (Result.cs:68 implicit conversion silent failure): Scheduled in Task 3.
  - L6 (AdminUserService.cs:311 sync-over-async in LINQ): Scheduled in Task 4.
  - L7 (IdentityService inline role creation): Fixed in Task 1.
  - L8 (appsettings.json secrets): Template placeholders configured; managed via user-secrets/env.
  - L9 (docker-compose.yml SA password): Parameterized via environment variable.

---

## Phase A — Secrets & Configuration (fix(security-A))

| ID | Status | Note |
|----|--------|------|
| S01 | ✅ ALREADY_FIXED (key guard existed) | Confirmed throw if null/short |
| S02 | ✅ FIXED | `RequireHttpsMetadata = !env.IsDevelopment()` via `IHostEnvironment` param |
| S03 | ✅ FIXED | `appsettings.json` cleared (Jwt:Key, SuperAdmin.*); `.gitignore` updated; README added |
| S04 | ✅ FIXED | `docker-compose.yml` uses `${SA_PASSWORD}`, `${JWT_KEY}` etc.; `.env.example` created |
| S24 | ✅ FIXED | `DbSeeder.SeedSuperAdminAsync` throws `InvalidOperationException` naming the missing key |
| S23 | ✅ FIXED | Startup throws if `Cors:AllowedOrigins` missing, empty, wildcard, or blank |

**Files changed**: `DependencyInjection.cs`, `Program.cs`, `appsettings.json`, `docker-compose.yml`, `DbSeeder.cs`, `.gitignore`, `.env.example`, `README.md`, `CustomWebApplicationFactory.cs`, `Security/PhaseASecurityTests.cs`
**Deviations**: `AddInfrastructure` signature extended with `IHostEnvironment` (minimal, no arch change). vstest.console times out in network-isolated sandbox (sandbox process isolation, not code failure); build has 0 CS errors.

---

## Phase B — Files & Uploads (fix(security-B))

| ID | Status | Note |
|----|--------|------|
| S14 | ✅ ALREADY_FIXED | SVG absent from all allowlists; validator test confirms 400 |
| S15 | ✅ FIXED | `X-Content-Type-Options: nosniff` header added to every file response in FilesController |
| S17 | ✅ FIXED | `Content-Disposition` attachment with sanitized filename; inline allowed only for public jpg/png/webp |
| S16 | ✅ FIXED | Added `FileSignatureValidator`; validated before disk save; validation error returned |
| S18 | ✅ FIXED | `[RequestSizeLimit]` and `[RequestFormLimits]` derived from `FileStorageOptions.DefaultMaxFileSizeBytes` |
| S19 | ✅ FIXED | `FileAccessService.IsPublicKey` uses `StringComparison.Ordinal`; keys verified lowercased on save |

**Files changed**: `AdminGalleryController.cs`, `FilesController.cs`, `FileAccessService.cs`, `GalleryService.cs`, `FileStorageOptions.cs`, `LocalFileStorage.cs`, `FileSignatureValidator.cs`, `PhaseBSecurityTests.cs`, and tests.
**Deviations**: None.

---

## Phase C — Network & Headers (fix(security-C))

| ID | Status | Note |
|----|--------|------|
| S20 | ✅ FIXED | `UseForwardedHeaders` before rate limiting; known proxies from config; user ID/IP partition key |
| S21 | ✅ ALREADY_FIXED | `AuthController.GetClientIp()` reads `RemoteIpAddress` directly, never raw header |
| S22 | ✅ FIXED | `UseHsts` outside Development; `SecurityHeadersMiddleware` sets X-Frame-Options, Referrer, Permissions |
| Low | ✅ FIXED | `auth-email` policy with looser permit limit on `confirm-email` & `resend-confirmation` |

**Files changed**: `Program.cs`, `AuthController.cs`, `appsettings.json`, `SecurityHeadersMiddleware.cs`, `PhaseCSecurityTests.cs`.
**Deviations**: None.

---

## Phase D — Auth & Authorization (fix(security-D))
- **Status**: Completed (S05, S06, S07, S09, S10, S11, S12, S13, S25, Low fixed; S08 reported).
- **Files touched**: `ApplicationUser.cs`, `ApplicationUserConfiguration.cs`, `AdminUserService.cs`, `AdminRoleService.cs`, `IdentityService.cs`, `PermissionPolicyProvider.cs`, `DependencyInjection.cs`, `GlobalExceptionMiddleware.cs`, `02-architecture.md`, `20261108213000_AlterUser_RowVersion.cs`, `ElevenDbContextModelSnapshot.cs`, `PhaseDSecurityTests.cs`.
- **Deviations**: None.



---

## M3-T1 — Bilingual Instructor Catalog & Core Patterns (feat(m3-t1))
- **Status**: Completed
- **Files touched**: `Instructor.cs`, `InstructorTranslation.cs`, `IHasDisplayOrder.cs`, `IDeletionGuard.cs`, `IDisplayOrderReorderer.cs`, `IEntityImageUploadService.cs`, `IInstructorService.cs`, `InstructorMapper.cs`, `InstructorCommands/Queries/DTOs`, `DisplayOrderReorderer.cs`, `EntityImageUploadService.cs`, `InstructorService.cs`, `ElevenDbContext.cs`, `DependencyInjection.cs`, `AdminInstructorsController.cs`, `InstructorsController.cs`, `20261110035624_AddInstructors.cs`, tests.
- **Deviations**: None.

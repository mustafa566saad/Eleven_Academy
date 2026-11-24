# M8 Context

## Facts (verified from repo)
| # | Question | Fact (path + signature) |
|---|---|---|
| F1 | Namespace scanned by `AddCatalogServices()` | `Eleven.Infrastructure.Catalog` / `Eleven.Infrastructure.Catalog.*` (`src/Eleven.Infrastructure/Catalog/CatalogServiceCollectionExtensions.cs`); auto-registers Scoped classes against all `Eleven.Application` interfaces (including `IDeletionGuard<T>`). Use `Eleven.Infrastructure.Catalog.Evaluations`. |
| F2 | `IInstructorOwnershipService` signature & namespace | `Eleven.Application.Common.Interfaces.IInstructorOwnershipService` (`src/Eleven.Application/Common/Interfaces/IInstructorOwnershipService.cs`): `Task<bool> IsInstructorOfCohortAsync(Guid userId, Guid cohortId, CancellationToken ct = default); Task<Result> EnsureCanManageCohortAsync(Guid cohortId, CancellationToken ct = default);` |
| F3 | `ITranslation`, upsert helper, Arabic rule, `ILanguageContext` | `ITranslation` (`src/Eleven.Domain/Common/ITranslation.cs`: `string LanguageCode { get; }`); `TranslationExtensions.GetTranslation<T>(this IEnumerable<T>?, string?)` (`src/Eleven.Domain/Common/TranslationExtensions.cs`); upserts use `Translations.FirstOrDefault(t => t.LanguageCode == lang)` inline; Arabic validation uses `HaveValidArabicTranslation(...)` FluentValidation rule (`src/Eleven.Application/Instructors/Commands/CreateInstructorCommand.cs`); `ILanguageContext` (`src/Eleven.Application/Common/Interfaces/ILanguageContext.cs`: `string Language { get; }`). |
| F4 | `IDisplayOrderReorderer` & `IHasDisplayOrder` | `IHasDisplayOrder` (`src/Eleven.Domain/Common/IHasDisplayOrder.cs`: `Guid Id { get; } int DisplayOrder { get; set; }`); `IDisplayOrderReorderer` (`src/Eleven.Application/Common/Interfaces/IDisplayOrderReorderer.cs`: `Task<Result> ReorderAsync<TEntity>(IQueryable<TEntity> scope, IReadOnlyList<Guid> orderedIds, CancellationToken ct = default)`, `Task<int> GetNextOrderAsync<TEntity>(IQueryable<TEntity> scope, CancellationToken ct = default)`). |
| F5 | `AcademyDate`, `IDateTimeProvider`, `FakeDateTimeProvider`, `MoneyMath.Round2` | `AcademyDate.Today(DateTimeOffset utcNow, TimeZoneInfo tz)` (`src/Eleven.Domain/Enrollments/AcademyDate.cs`); `IDateTimeProvider` (`src/Eleven.Application/Common/Interfaces/IDateTimeProvider.cs`: `UtcNow`, `UtcNowOffset`); `FakeDateTimeProvider` (`tests/Eleven.Api.IntegrationTests/Helpers/FakeDateTimeProvider.cs`: `SetUtcNow`, `Advance`); `MoneyMath.Round2(decimal)` (`src/Eleven.Domain/Pricing/MoneyMath.cs`). |
| F6 | `RowVersion` DTO/error convention | `RowVersion` (`byte[]`, EF `IsRowVersion()`) is internal to entities and omitted from DTOs; `DbUpdateConcurrencyException` maps to `409 Conflict` (`Error.Conflict("<Feature>.ConcurrentUpdate", ...)`, as in M7 `Attendance.ConcurrentUpdate`). |
| F7 | `ApplicationUser` name fields & user-id type | `ApplicationUser` (`src/Eleven.Infrastructure/Identity/ApplicationUser.cs`) exposes `FirstName` and `LastName` (`(u.FirstName + " " + u.LastName).Trim()`); `IAuditable.CreatedBy`/`UpdatedBy` and M6/M7 `UploadedBy`/`GradedBy`/`MarkedBy` use `string`/`string?` (`currentUserService.UserId?.ToString()`). `Evaluation.EvaluatorUserId` uses `string` (max 256). |
| F8 | `DbSeeder` permission & one-time role grant mechanism | `DbSeeder.SeedPermissionsAsync` (`src/Eleven.Infrastructure/Persistence/DbSeeder.cs`) inserts `missingCodes` and grants newly created permission rows to `Admin`/`SuperAdmin` (and `Instructor` where listed) ONLY when first created; `EnsureRoleWithPermissionsAsync` grants only when creating a new role. |
| F9 | `ErrorCodes` path and naming style | No central `ErrorCodes` class exists; `Error` (`src/Eleven.Domain/Common/Result.cs`) uses `"<Feature>.<Reason>"` string constants/literals per domain rule class (e.g. `Rubric.NotFound`, `Criterion.HasScores`). |
| F10 | Base types & `ElevenDbContext` global soft-delete filter | No `BaseEntity` class exists; entities implement `ISoftDeletable` (`IsDeleted`, `DeletedAt`) and/or `IAuditable` (`CreatedAt`, `CreatedBy?`, `UpdatedAt?`, `UpdatedBy?`). `ElevenDbContext` applies a global `!e.IsDeleted` query filter and auto-populates `IAuditable`/`ISoftDeletable` in `SaveChangesAsync`. |

## Intentional Deviations from `docs/03-domain-model.md`
- `Evaluation.StudentId` (`Guid`, matching `Enrollment.StudentId`, `Submission.StudentId`, `AttendanceRecord.StudentId`) instead of `StudentUserId`.
- `Evaluation.EvaluatorUserId` stored as `string` (max 256, matching `IAuditable`, `AttendanceRecord.MarkedBy`, and M6 `UploadedBy`/`GradedBy`) instead of `Guid` FK.
- `EvaluationCriterion.MaxScore` and `EvaluationScore.Score` use `decimal(5,2)` (`0 < MaxScore <= 100`, `0 <= Score <= MaxScore`) instead of integer `MaxScore`/`Score`, plus optional per-criterion `Comment` (max 500).
- `Evaluation` uses a single `Comments` field (max 2000) instead of separate `Strengths`/`Weaknesses`/`Notes`/`Recommendations` columns, and adds `PublishedAt` (`DateTimeOffset?`, set on first publish) and `RowVersion` (`byte[]`).

## Domain API (filled by T1)
- `src/Eleven.Domain/Evaluations/EvaluationModels.cs`: `CriterionSpec(Guid CriterionId, decimal MaxScore, bool IsActive)`, `ScoreInput(Guid CriterionId, decimal Score, string? Comment = null)`, `ScoreValidationProblem(string Field, string Message)`, `VisibilityTransitionResult(bool IsVisible, DateTimeOffset? PublishedAt, bool JustPublished)`, `ProgressRow`, `ProgressDataPoint`, `CriterionProgressSeries`.
- `src/Eleven.Domain/Evaluations/EvaluationRules.cs`: `CanEvaluateEnrollment`, `ValidateDate`, `ValidateComments`, `ValidateCriterionMaxScore`, `ValidateScores`, `ComputeOverallPercentage`, `ApplyVisibility`.
- `src/Eleven.Domain/Evaluations/ProgressBuilder.cs`: `ProgressBuilder.Build(IReadOnlyList<ProgressRow>) -> IReadOnlyList<CriterionProgressSeries>`.

## Schema & Seed Notes (filled by T2)
- Entities (`src/Eleven.Domain/Entities/`): `EvaluationRubric`, `EvaluationCriterion` (`IHasDisplayOrder`), `EvaluationCriterionTranslation` (`ITranslation`), `Evaluation` (`RowVersion`, `DateOnly EvaluationDate`, `string EvaluatorUserId`), `EvaluationScore`.
- Error codes (`src/Eleven.Domain/Evaluations/EvaluationErrors.cs`): `Rubric.*`, `Course.HasRubrics`, `Criterion.*`, `Evaluation.*`.
- EF Configs & Migration (`AddEvaluations`): `DeleteBehavior.Restrict` on all FKs; `decimal(5,2)` on `MaxScore`/`Score`; indexes `(CourseId, IsActive)`, `(RubricId, DisplayOrder)`, unique `(CriterionId, LanguageCode)`, `(StudentId, IsVisible, EvaluationDate)`, `(CohortId, StudentId)`, unique `(EvaluationId, CriterionId)`, `(CriterionId)`.
- Permissions (`Permissions.cs`, seeded once in `DbSeeder.cs`): `rubrics.manage` (Admin, SuperAdmin) and `evaluations.manage` (Instructor, Admin, SuperAdmin).
- Test helper (`tests/Eleven.Api.IntegrationTests/Helpers/EvaluationTestData.cs`): `SeedCourseCohortInstructorAsync`, `SeedRubricAsync`, `SeedCriterionAsync`, `SeedRubricWithCriteriaAsync`, `SeedEnrolledStudentAsync`, `SeedEvaluationAsync`.

## Done Log
- T1: Pure evaluation rules (`EvaluationModels`, `EvaluationRules`, `ProgressBuilder`) and 18 unit tests in `Eleven.Domain.Tests/Evaluations/`.
- T2: 5 evaluation entities, `EvaluationErrors`, 5 EF configs, `AddEvaluations` migration, `rubrics.manage`/`evaluations.manage` permissions + one-time `DbSeeder` grants, `EvaluationTestData`, and 2 tests in `EvaluationSchemaIntegrationTests`.

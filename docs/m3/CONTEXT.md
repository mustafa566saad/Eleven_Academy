# M3 Context

## Patterns from T1 (paths + signatures)

### Core Patterns
- `src/Eleven.Application/Common/Interfaces/IDeletionGuard.cs`: `public interface IDeletionGuard<TEntity> { Task<Result> CanDeleteAsync(Guid id, CancellationToken cancellationToken = default); }`
- `src/Eleven.Application/Common/Interfaces/IDisplayOrderReorderer.cs`: `public interface IDisplayOrderReorderer { Task<Result> ReorderAsync<TEntity>(IQueryable<TEntity> scope, IReadOnlyList<Guid> orderedIds, CancellationToken cancellationToken = default) where TEntity : class, IHasDisplayOrder; Task<int> GetNextOrderAsync<TEntity>(IQueryable<TEntity> scope, CancellationToken cancellationToken = default) where TEntity : class, IHasDisplayOrder; }`
- `src/Eleven.Infrastructure/Common/DisplayOrderReorderer.cs`: `public class DisplayOrderReorderer(ElevenDbContext dbContext) : IDisplayOrderReorderer`
- `src/Eleven.Application/Common/Interfaces/IEntityImageUploadService.cs`: `public interface IEntityImageUploadService { Task<Result<string>> UploadImageAsync(Stream stream, string fileName, string contentType, string folder, string? oldFileKey = null, CancellationToken cancellationToken = default); Task<Result> DeleteImageAsync(string? fileKey, CancellationToken cancellationToken = default); }`
- `src/Eleven.Infrastructure/Services/EntityImageUploadService.cs`: `public class EntityImageUploadService(IFileStorage fileStorage, ILogger<EntityImageUploadService> logger) : IEntityImageUploadService`

### Instructor Feature
- `src/Eleven.Application/Common/Interfaces/IInstructorService.cs`: `public interface IInstructorService { Task<Result<PagedResult<AdminInstructorDto>>> GetAdminInstructorsAsync(bool? isActive, int page, int pageSize, CancellationToken cancellationToken = default); Task<Result<AdminInstructorDto>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default); Task<Result<AdminInstructorDto>> CreateAsync(Guid? userId, int? displayOrder, bool isActive, IReadOnlyList<InstructorTranslationDto> translations, CancellationToken cancellationToken = default); Task<Result<AdminInstructorDto>> UpdateAsync(Guid id, Guid? userId, int displayOrder, bool isActive, IReadOnlyList<InstructorTranslationDto> translations, CancellationToken cancellationToken = default); Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default); Task<Result<IReadOnlyList<AdminInstructorDto>>> ReorderAsync(IReadOnlyList<Guid> orderedIds, CancellationToken cancellationToken = default); Task<Result<PagedResult<InstructorDto>>> GetPublicInstructorsAsync(string language, int page, int pageSize, CancellationToken cancellationToken = default); Task<Result<AdminInstructorDto>> UploadPhotoAsync(Guid id, Stream stream, string fileName, string contentType, CancellationToken cancellationToken = default); Task<Result> DeletePhotoAsync(Guid id, CancellationToken cancellationToken = default); }`
- `src/Eleven.Infrastructure/Services/InstructorService.cs`: `public class InstructorService(ElevenDbContext dbContext, IDateTimeProvider dateTimeProvider, IDisplayOrderReorderer displayOrderReorderer, IEntityImageUploadService imageUploadService, ILogger<InstructorService> logger) : IInstructorService`
- `src/Eleven.Application/Instructors/Commands/CreateInstructorCommand.cs`: `public record CreateInstructorCommand(Guid? UserId, int? DisplayOrder, bool IsActive, IReadOnlyList<InstructorTranslationDto> Translations) : ICommand<AdminInstructorDto>;` (Handler: `CreateInstructorCommandHandler : ICommandHandler<CreateInstructorCommand, AdminInstructorDto>`)
- `src/Eleven.Application/Instructors/Commands/UpdateInstructorCommand.cs`: `public record UpdateInstructorCommand(Guid Id, Guid? UserId, int DisplayOrder, bool IsActive, IReadOnlyList<InstructorTranslationDto> Translations) : ICommand<AdminInstructorDto>;` (Handler: `UpdateInstructorCommandHandler : ICommandHandler<UpdateInstructorCommand, AdminInstructorDto>`)
- `src/Eleven.Application/Instructors/Commands/DeleteInstructorCommand.cs`: `public record DeleteInstructorCommand(Guid Id) : ICommand<bool>;` (Handler: `DeleteInstructorCommandHandler(IEnumerable<IDeletionGuard<Instructor>> guards, IInstructorService instructorService) : ICommandHandler<DeleteInstructorCommand, bool>`)
- `src/Eleven.Application/Instructors/Commands/ReorderInstructorsCommand.cs`: `public record ReorderInstructorsCommand(IReadOnlyList<Guid> Ids) : ICommand<IReadOnlyList<AdminInstructorDto>>;` (Handler: `ReorderInstructorsCommandHandler : ICommandHandler<ReorderInstructorsCommand, IReadOnlyList<AdminInstructorDto>>`)
- `src/Eleven.Application/Instructors/Commands/UploadInstructorPhotoCommand.cs`: `public record UploadInstructorPhotoCommand(Guid Id, Stream Stream, string FileName, string ContentType) : ICommand<AdminInstructorDto>;` (Handler: `UploadInstructorPhotoCommandHandler : ICommandHandler<UploadInstructorPhotoCommand, AdminInstructorDto>`)
- `src/Eleven.Application/Instructors/Commands/DeleteInstructorPhotoCommand.cs`: `public record DeleteInstructorPhotoCommand(Guid Id) : ICommand<bool>;` (Handler: `DeleteInstructorPhotoCommandHandler : ICommandHandler<DeleteInstructorPhotoCommand, bool>`)
- `src/Eleven.Application/Instructors/Queries/InstructorQueries.cs`: `GetAdminInstructorsQuery(bool? IsActive = null, int Page = 1, int PageSize = 10) : IQuery<PagedResult<AdminInstructorDto>>`, `GetAdminInstructorByIdQuery(Guid Id) : IQuery<AdminInstructorDto>`, `GetPublicInstructorsQuery(int Page = 1, int PageSize = 10) : IQuery<PagedResult<InstructorDto>>`
- `src/Eleven.Api/Controllers/AdminInstructorsController.cs`: `[Authorize] [Route("api/v{version:apiVersion}/admin/instructors")] public class AdminInstructorsController(IDispatcher dispatcher) : BaseApiController`
- `src/Eleven.Api/Controllers/InstructorsController.cs`: `[AllowAnonymous] [Route("api/v{version:apiVersion}/instructors")] public class InstructorsController(IDispatcher dispatcher) : BaseApiController`
- `tests/Eleven.Api.IntegrationTests/InstructorsIntegrationTests.cs`: `public class InstructorsIntegrationTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>`

### Shared Helpers
- `src/Eleven.Domain/Common/TranslationExtensions.cs`: `public static T? GetTranslation<T>(this IEnumerable<T>? translations, string? lang) where T : class, ITranslation;` (upsert via `Translations.FirstOrDefault(t => t.LanguageCode == lang)` in update handlers)
- `src/Eleven.Application/Instructors/Commands/CreateInstructorCommand.cs`: `HaveValidArabicTranslation(IReadOnlyList<InstructorTranslationDto>? translations)` (FluentValidation rule requiring `ar` translation with non-empty name/content)
- `src/Eleven.Domain/Common/PagedResult.cs`: `public class PagedResult<T>(IReadOnlyList<T> items, int totalCount, int page, int pageSize);` (request pagination uses `int page = 1, int pageSize = 10` clamped to max 100)
- `src/Eleven.Application/Common/Interfaces/IDisplayOrderReorderer.cs`: `Task<int> GetNextOrderAsync<TEntity>(IQueryable<TEntity> scope, CancellationToken cancellationToken = default) where TEntity : class, IHasDisplayOrder;`
- `src/Eleven.Domain/Common/Result.cs`: `public sealed record Error(string Code, string Description, ErrorType Type = ErrorType.Failure)` (standardized string constants: `Instructor.NotFound`, `Instructor.ArabicRequired`, `Reorder.DuplicateIds`, `Reorder.MissingIds`, `Reorder.ExtraIds`)

## Registration (filled by T2)
- `src/Eleven.Infrastructure/Catalog/CatalogServiceCollectionExtensions.cs`: `public static IServiceCollection AddCatalogServices(this IServiceCollection services, Assembly? infrastructureAssembly = null, Assembly? applicationAssembly = null)` (scans `Eleven.Infrastructure.Catalog` and auto-registers Scoped implementations for all `Eleven.Application` interfaces).

## Test helpers (filled by T2)
- `tests/Eleven.Api.IntegrationTests/Helpers/CatalogTestData.cs`: static helpers `CreateCourse`, `SeedCourseAsync`, `CreateCohort`, `SeedCohortAsync` (sets `EnrolledCount` via `db.Entry(c).Property(...).CurrentValue`), `CreateSession`, `SeedSessionAsync`, `CreateRecording`, `SeedRecordingAsync`.

## Done log
- T1: Bilingual Instructor catalog with photo & display order; established IDeletionGuard<T>, DisplayOrderReorderer, IEntityImageUploadService.
- T2: M3 catalog schema (Course, CourseTranslation, CourseInstructor, Cohort, Session, Recording), AddCatalogServices auto-scanner, CatalogTestData helpers; migration M3_CatalogSchema.
- T3: Course admin CRUD (`ICourseService`, `CourseService`, `AdminCoursesController`); unique slug, ar/en translation fallback, IDeletionGuard<Course> support.
- T4: Course-instructor assignment (`ICourseInstructorService`, `CourseInstructorService`, `AdminCourseInstructorsController`, `InstructorAssignedToCoursesGuard`).
- T5: Course thumbnail & reorder (`ICourseThumbnailService`, `CourseThumbnailService`, `ICourseOrderService`, `CourseOrderService`, `AdminCourseThumbnailController`, `AdminCourseOrderController`).
- T6: Public course catalog (`CourseDto`, `CourseDetailDto`, `ICatalogQueryService`, `CatalogQueryService`, `CoursesController`); projected queries, filters (`q`, `instructorId`, `slug`).
- T7: Cohort admin CRUD (`CohortCapacityRules`, `ICohortService`, `CohortService`, `AdminCohortsController`); capacity/reservation rules, `AvailableSeats` projection, `CourseHasCohortsGuard` and `CohortHasEnrollmentsGuard` (IDeletionGuard).
- T8: Atomic seat reservation (`ICohortSeatService`, `CohortSeatService`); conditional `ExecuteUpdateAsync` without SaveChanges/own tx, participates in caller's tx.
- T9: Sessions management (`SessionRules`, `ISessionService`, `SessionService`, `AdminSessionsController`, `CohortHasSessionsGuard`); type constraints (Live/InPerson/Recorded), scoped reorder, date boundaries.


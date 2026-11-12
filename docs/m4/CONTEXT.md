# M4 Context

## Patterns from M3 (paths + signatures)
- `src/Eleven.Application/Common/Interfaces/ICourseService.cs`: `public interface ICourseService { Task<Result<PagedResult<AdminCourseDto>>> GetAdminCoursesAsync(bool? isPublished, int page, int pageSize, CancellationToken cancellationToken = default); Task<Result<AdminCourseDto>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default); Task<Result<AdminCourseDto>> CreateAsync(string slug, bool isPublished, int? displayOrder, IReadOnlyList<CourseTranslationDto> translations, CancellationToken cancellationToken = default); Task<Result<AdminCourseDto>> UpdateAsync(Guid id, string slug, bool isPublished, int displayOrder, IReadOnlyList<CourseTranslationDto> translations, CancellationToken cancellationToken = default); Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default); }`
- `src/Eleven.Infrastructure/Catalog/CourseService.cs`: `public class CourseService(ElevenDbContext dbContext, IDateTimeProvider dateTimeProvider, IDisplayOrderReorderer displayOrderReorderer, ILogger<CourseService> logger) : ICourseService`
- `src/Eleven.Application/Courses/Commands/CreateCourseCommand.cs`: `public record CreateCourseCommand(string Slug, bool IsPublished, int? DisplayOrder, IReadOnlyList<CourseTranslationDto> Translations) : ICommand<AdminCourseDto>;` (Handler: `CreateCourseCommandHandler(ICourseService courseService) : ICommandHandler<CreateCourseCommand, AdminCourseDto>`)
- `src/Eleven.Api/Controllers/AdminCoursesController.cs`: `[Authorize] [Route("api/v{version:apiVersion}/admin/courses")] public class AdminCoursesController(IDispatcher dispatcher) : BaseApiController`
- `tests/Eleven.Api.IntegrationTests/Catalog/CatalogEndToEndIntegrationTests.cs`: `public class CatalogEndToEndIntegrationTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>`
- `src/Eleven.Application/Common/Interfaces/IDeletionGuard.cs`: `public interface IDeletionGuard<TEntity> { Task<Result> CanDeleteAsync(Guid id, CancellationToken cancellationToken = default); }`
- `tests/Eleven.Api.IntegrationTests/Helpers/CatalogTestData.cs`: `public static class CatalogTestData { public static Course CreateCourse(...); public static async Task<Course> SeedCourseAsync(...); public static Cohort CreateCohort(...); public static async Task<Cohort> SeedCohortAsync(...); public static Session CreateSession(...); public static async Task<Session> SeedSessionAsync(...); public static Recording CreateRecording(...); public static async Task<Recording> SeedRecordingAsync(...); }`
- `src/Eleven.Infrastructure/Catalog/CatalogServiceCollectionExtensions.cs`: `public static IServiceCollection AddCatalogServices(this IServiceCollection services, Assembly? infrastructureAssembly = null, Assembly? applicationAssembly = null)`
- `src/Eleven.Domain/Common/PagedResult.cs`: `public class PagedResult<T>(IReadOnlyList<T> items, int totalCount, int page, int pageSize);` (`PaginationParams` does not exist; queries/endpoints accept `int page = 1, int pageSize = 10` clamped to 1..100)
- `src/Eleven.Domain/Common/Result.cs`: `public sealed record Error(string Code, string Description, ErrorType Type = ErrorType.Failure);` (No dedicated `ErrorCodes` class; string constants used directly, e.g. `"Course.NotFound"`, `"Course.SlugConflict"`)
- `Money` type: None (does not exist; use `decimal` with precision `(18, 2)` in EGP, rounded with `MidpointRounding.AwayFromZero`)

## Pricing domain API (filled by T1-T3)

## Schema notes (filled by T4)

## Done log

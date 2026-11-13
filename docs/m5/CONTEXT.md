# M5 Context
## Patterns from M3/M4 (paths + signatures)
- `src/Eleven.Application/Common/Interfaces/ICohortSeatService.cs`: `public interface ICohortSeatService { Task<Result> ReserveSeatAsync(Guid cohortId, CancellationToken cancellationToken = default); Task<Result> ReleaseSeatAsync(Guid cohortId, CancellationToken cancellationToken = default); }`
- `src/Eleven.Domain/Pricing/PricingCalculationService.cs`: `public static class PricingCalculationService { public static PriceBreakdown Calculate(PricingInput input); }`
- `src/Eleven.Domain/Pricing/PricingRecords.cs`: `public record PricingInput(decimal BasePrice, PlanConfig Plan, IReadOnlyList<DiscountInput> Discounts, IReadOnlyDictionary<Guid, DiscountUsage> Usage, IReadOnlyList<string> CouponCodes, DateTimeOffset AsOf);`
- `src/Eleven.Domain/Pricing/PricingRecords.cs`: `public record SnapshotPriceData(int SchemaVersion, PricingPlanType PlanType, decimal Subtotal, IReadOnlyList<AppliedDiscount> AppliedDiscounts, decimal Total, IReadOnlyList<decimal> Installments, string Currency, DateTimeOffset CalculatedAt);`
- `src/Eleven.Infrastructure/Catalog/Pricing/PricingPreviewService.cs`: `public class PricingPreviewService(ElevenDbContext dbContext, IDateTimeProvider dateTimeProvider, ILogger<PricingPreviewService> logger) : IPricingPreviewService { public Task<Result<PriceBreakdown>> CalculateAsync(CalculatePriceRequest request, CancellationToken cancellationToken = default); }`
- `src/Eleven.Application/Common/Interfaces/IDeletionGuard.cs`: `public interface IDeletionGuard<TEntity> { Task<Result> CanDeleteAsync(Guid id, CancellationToken cancellationToken = default); }`
- `tests/Eleven.Api.IntegrationTests/Helpers/CatalogTestData.cs`: `public static class CatalogTestData { public static Course CreateCourse(...); public static Task<Course> SeedCourseAsync(...); public static Cohort CreateCohort(...); public static Task<Cohort> SeedCohortAsync(...); }`
- `src/Eleven.Infrastructure/Catalog/CatalogServiceCollectionExtensions.cs`: `public static class CatalogServiceCollectionExtensions { public static IServiceCollection AddCatalogServices(this IServiceCollection services, Assembly? infrastructureAssembly = null, Assembly? applicationAssembly = null); }`
- `src/Eleven.Application/Common/Interfaces/ICurrentUserService.cs`: `public interface ICurrentUserService { Guid? UserId { get; } string? Email { get; } bool IsAuthenticated { get; } IReadOnlyList<string> Roles { get; } IReadOnlyList<string> Permissions { get; } bool HasPermission(string permission); }`
- `src/Eleven.Application/Common/Interfaces/IDateTimeProvider.cs`: `public interface IDateTimeProvider { DateTime UtcNow { get; } DateTimeOffset UtcNowOffset { get; } }`
- `tests/Eleven.Api.IntegrationTests/CustomWebApplicationFactory.cs`: `public class CustomWebApplicationFactory : WebApplicationFactory<Program> { protected override void ConfigureWebHost(IWebHostBuilder builder); }`
- `src/Eleven.Domain/Entities/SiteSetting.cs`: `public class SiteSetting : IAuditable { public Guid Id { get; set; } public string Key { get; set; } public string ValueType { get; set; } public string? Value { get; set; } public bool IsPublic { get; set; } }`
- `src/Eleven.Infrastructure/Catalog/CourseService.cs`: `public class CourseService(ElevenDbContext dbContext, IDateTimeProvider dateTimeProvider, IDisplayOrderReorderer displayOrderReorderer, ILogger<CourseService> logger) : ICourseService { public Task<Result<PagedResult<AdminCourseDto>>> GetAdminCoursesAsync(...); public Task<Result<AdminCourseDto>> GetByIdAsync(...); public Task<Result<AdminCourseDto>> CreateAsync(...); public Task<Result<AdminCourseDto>> UpdateAsync(...); public Task<Result> DeleteAsync(...); }`
- `src/Eleven.Api/Controllers/AdminCoursesController.cs`: `[Authorize] [Route("api/v{version:apiVersion}/admin/courses")] public class AdminCoursesController(IDispatcher dispatcher) : BaseApiController { public Task<IActionResult> GetAll(...); public Task<IActionResult> GetById(...); public Task<IActionResult> Create(...); public Task<IActionResult> Update(...); public Task<IActionResult> Delete(...); }`
- `tests/Eleven.Api.IntegrationTests/Courses/AdminCoursesIntegrationTests.cs`: `public class AdminCoursesIntegrationTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory> { ... }`

## Enrollment domain API (filled by T1-T3)
- `src/Eleven.Domain/Enrollments/EnrollmentEnums.cs`: `EnrollmentStatus { Active, Suspended, Completed, Cancelled }`, `InstallmentStatus { Pending, Paid, Overdue, Waived }`, `PaymentStatus { Completed, Refunded }`, `PaymentMethod { Cash, Gateway }`
- `src/Eleven.Domain/Enrollments/ScheduleItem.cs`: `public record ScheduleItem(int Sequence, DateOnly DueDate, decimal Amount);`
- `src/Eleven.Domain/Enrollments/InstallmentScheduleGenerator.cs`: `public static class InstallmentScheduleGenerator { public static IReadOnlyList<ScheduleItem> Generate(IReadOnlyList<decimal> amounts, DateOnly firstDueDate); }` (item 0 anchored to firstDueDate; item i anchored to original day-of-month, clamped to month end)
- `src/Eleven.Domain/Enrollments/AcademyDate.cs`: `public static class AcademyDate { public static DateOnly Today(DateTimeOffset utcNow, TimeZoneInfo tz); }` (converts utcNow to tz without external tzdata dependency)

## Schema notes (filled by T4)

## Done log
- T1: Pure enums (EnrollmentStatus, InstallmentStatus, PaymentStatus, PaymentMethod), ScheduleItem, InstallmentScheduleGenerator (month-clamped anchor day), AcademyDate.Today (tz conversion), unit tests.


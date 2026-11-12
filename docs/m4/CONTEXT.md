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
- `src/Eleven.Domain/Pricing/PricingEnums.cs`: `PricingPlanType { Full, Monthly }`, `DiscountType { Percentage, FixedAmount }`, `StackingPolicy { Exclusive, Stackable }`, `DiscountRejectionReason { Inactive, CouponRequired, CodeMismatch, NotStarted, Expired, GlobalLimitReached, UserLimitReached, NotStackable }`
- `src/Eleven.Domain/Pricing/PricingRecords.cs`: `PlanConfig(PricingPlanType Type, int InstallmentsCount)`, `DiscountInput(Guid Id, string? Code, DiscountType Type, decimal Value, StackingPolicy Stacking, bool IsActive, DateTimeOffset? StartsAt, DateTimeOffset? EndsAt, int? GlobalLimit, int? PerUserLimit)`, `DiscountUsage(int GlobalUsed, int UserUsed)`, `PricingInput(decimal BasePrice, PlanConfig Plan, IReadOnlyList<DiscountInput> Discounts, IReadOnlyDictionary<Guid, DiscountUsage> Usage, IReadOnlyList<string> CouponCodes, DateTimeOffset AsOf)`, `AppliedDiscount(Guid Id, string? Code, DiscountType Type, decimal Value, decimal AmountOff)`, `RejectedDiscount(Guid Id, DiscountRejectionReason Reason)`, `PriceBreakdown(decimal Subtotal, IReadOnlyList<AppliedDiscount> Applied, IReadOnlyList<RejectedDiscount> Rejected, decimal DiscountTotal, decimal Total, PricingPlanType PlanType, IReadOnlyList<decimal> Installments, string Currency)`, `SnapshotPriceData(int SchemaVersion, PricingPlanType PlanType, decimal Subtotal, IReadOnlyList<AppliedDiscount> AppliedDiscounts, decimal Total, IReadOnlyList<decimal> Installments, string Currency, DateTimeOffset CalculatedAt)`
- `src/Eleven.Domain/Pricing/MoneyMath.cs`: `public static decimal Round2(decimal value)` (MidpointRounding.AwayFromZero)
- `src/Eleven.Domain/Pricing/InstallmentSplitter.cs`: `public static IReadOnlyList<decimal> Split(decimal total, int count)` (base floor/truncated to 2 decimals, remainder in last installment, sum == total)
- `src/Eleven.Domain/Pricing/DiscountEligibility.cs`: `public static DiscountRejectionReason? Evaluate(DiscountInput d, DiscountUsage usage, IReadOnlyList<string> couponCodes, DateTimeOffset asOf)` (rule order: !IsActive -> CouponRequired/CodeMismatch -> NotStarted -> Expired -> GlobalLimitReached -> UserLimitReached)
- `src/Eleven.Domain/Pricing/PricingCalculationService.cs`: `public static PriceBreakdown Calculate(PricingInput input)` (exclusive vs stackable comparison, percentage-then-fixed application with Round2, installments calculation, EGP currency)

## Schema notes (filled by T4)
- Entities: `PricingPlan`, `Package`, `PackageTranslation`, `PackageCourse`, `Discount`.
- What a plan attaches to: `PricingPlan` attaches to `Course` (`CourseId` FK → `Course`, DeleteBehavior.Restrict).
- Migration: `M4_PricingSchema` covers `PricingPlans`, `Packages`, `PackageTranslations`, `PackageCourses`, and `Discounts`.
- Decimal convention: `decimal(18,2)` applied on all money and rate values (`Price`, `DiscountedPrice`, `InstallmentAmount`, `Value`).
- Indexes & uniqueness: FK indexes on all foreign keys; unique index on `(PackageId, LanguageCode)`; unique index on `(PackageId, CourseId)`; filtered unique index on `Discount.Code` (`[IsDeleted] = 0 AND [Code] IS NOT NULL`); compound index on `Discount(IsActive, StartsAt, EndsAt)`.

## Done log
- T1: Pure pricing domain types, records, MoneyMath.Round2, InstallmentSplitter.Split, and SnapshotPriceData JSON contract. All covered by domain unit tests.
- T2: Pure discount eligibility evaluation with exact 6-step rule precedence, inclusive date/usage boundary handling, and comprehensive unit tests.
- T3: Pure PricingCalculationService with exclusive vs stackable selection, percentage-then-fixed application on running total, defensive validation, and 100% branch coverage.
- T4: M4 pricing schema entities and EF configurations created, `M4_PricingSchema` migration generated, verified on Testcontainers SQL with unique and soft-delete index tests.
- T5: PricingPlan admin CRUD (IPricingPlanService, PricingPlanService, AdminPricingPlansController, CourseHasPricingPlansGuard) with dictionary validation, filters, and integration test suite.
- T6: Package admin CRUD (IPackageService, PackageService, AdminPackagesController, PackageMapper) with ar/en fallback, translation upsert, IDeletionGuard<Package> runner, and integration test suite.
- T7: Package-course assignment (IPackageCourseService, PackageCourseService, AdminPackageCoursesController, CourseInPackageGuard) with atomic replace set, minimum/duplicate/not-found validations, and integration tests.
- T8: Discount admin CRUD (IDiscountService, DiscountService, AdminDiscountsController, DiscountMapper) with uppercase normalization, field validations, code uniqueness & soft-delete reuse, and integration tests.
- T9: Pricing preview endpoint (IPricingPreviewService, PricingPreviewService, AdminPricingController) delegating pure domain calculation with scope and coupon matching, usage overrides, and integration tests.
- T10: M4 closed with docs/m4-pricing.md, E2E integration test (Monthly plan with coupon + fixed discount + clean-DB idempotent seed), 100% branch coverage verified on PricingCalculationService.



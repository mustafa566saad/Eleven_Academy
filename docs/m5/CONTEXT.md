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
- `src/Eleven.Domain/Enrollments/InstallmentState.cs`: `public record InstallmentState(Guid Id, int Sequence, DateOnly DueDate, decimal Amount, decimal PaidAmount, InstallmentStatus Status);`
- `src/Eleven.Domain/Enrollments/AllocationLine.cs`: `public record AllocationLine(Guid InstallmentId, decimal Amount);`
- `src/Eleven.Domain/Enrollments/PaymentAllocator.cs`: `public static class PaymentAllocator { public static Result<IReadOnlyList<AllocationLine>> Allocate(decimal amount, IReadOnlyList<InstallmentState> installments, Guid? targetInstallmentId); public static InstallmentState Apply(InstallmentState state, decimal amount); public static InstallmentState Reverse(InstallmentState state, decimal amount); }`
- `src/Eleven.Domain/Enrollments/InstallmentRules.cs`: `public static class InstallmentRules { public static InstallmentStatus EffectiveStatus(InstallmentState state, DateOnly today); }`
- `src/Eleven.Domain/Enrollments/EnrollmentBalance.cs`: `public record EnrollmentBalance(decimal TotalAmount, decimal PaidAmount, decimal Outstanding, decimal OverdueAmount, int OverdueCount);`
- `src/Eleven.Domain/Enrollments/BalanceCalculator.cs`: `public static class BalanceCalculator { public static EnrollmentBalance Calculate(IReadOnlyList<InstallmentState> installments, DateOnly today); }`
- `src/Eleven.Domain/Enrollments/AccessDecision.cs`: `public enum AccessDecision { Allowed, DeniedStatus, DeniedOverdue }`
- `src/Eleven.Domain/Enrollments/EnrollmentAccessPolicy.cs`: `public static class EnrollmentAccessPolicy { public static AccessDecision HasAccess(EnrollmentStatus status, IReadOnlyList<InstallmentState> installments, DateOnly today, int graceDays); }`
- `src/Eleven.Domain/Enrollments/EnrollmentTransitions.cs`: `public enum EnrollmentAction { Suspend, Reactivate, Complete, Cancel }`, `public static class EnrollmentTransitions { public static Result<EnrollmentStatus> Apply(EnrollmentStatus currentStatus, EnrollmentAction action); }`

## Schema notes (filled by T4)
- Entities: `Enrollment`, `Installment`, `Payment`, `PaymentAllocation`, `DiscountRedemption`.
- Migration: `M5_EnrollmentSchema` covers all 5 enrollment, installment, payment, and discount redemption tables.
- Precision & concurrency: `decimal(18,2)` on all money columns; `RowVersion` timestamp on `Enrollment` and `Installment`.
- FKs & deletion: `DeleteBehavior.Restrict` on all foreign keys.
- Value converter: `SnapshotPriceData` stored as JSON text on `Enrollment`.
- Indexes:
  - Every FK indexed.
  - Unique index on `Enrollment(StudentId, CohortId)` filtered to `[IsDeleted] = 0 AND [Status] IN (0, 1)`.
  - Compound indexes on `Installment(EnrollmentId, DueDate)` and `Installment(Status, DueDate)`.
  - Indexes on `Payment(EnrollmentId)`, `Payment(ReceivedAt)`, and unique filtered on `Payment(EnrollmentId, ClientRequestId)`.
  - Indexes on `PaymentAllocation(PaymentId)` and `PaymentAllocation(InstallmentId)`.
  - Indexes on `DiscountRedemption(DiscountId)`, `DiscountRedemption(DiscountId, StudentId)`, and unique on `DiscountRedemption(EnrollmentId, DiscountId)`.
- Options & seed: `AcademyOptions` validated at startup; `GraceDays = 3` site setting seeded idempotently.

## Enrollment & Payment Application & Service API (filled by T5-T11)
- `src/Eleven.Application/Common/Interfaces/IEnrollmentService.cs`: `public interface IEnrollmentService { Task<Result<EnrollmentDetailDto>> CreateAsync(CreateEnrollmentRequest request, CancellationToken cancellationToken = default); }`
- `src/Eleven.Application/Common/Interfaces/IPricingInputBuilder.cs`: `public interface IPricingInputBuilder { Task<PricingInput> BuildAsync(PricingPlan plan, Guid studentId, IReadOnlyList<string>? couponCodes, DateTimeOffset asOf, CancellationToken cancellationToken = default); }` (Duplication note: M4 preview service does not expose a reusable builder, so IPricingInputBuilder was created in M5).
- `src/Eleven.Application/Common/Interfaces/IEnrollmentQueryService.cs`: `public interface IEnrollmentQueryService { Task<Result<PagedResult<AdminEnrollmentSummaryDto>>> GetAdminEnrollmentsAsync(...); Task<Result<EnrollmentDetailDto>> GetByIdAsync(...); Task<Result<EnrollmentInstallmentsDto>> GetInstallmentsAsync(...); }`
- `src/Eleven.Application/Common/Interfaces/IPaymentService.cs`: `public interface IPaymentService { Task<Result<RecordCashPaymentResult>> RecordCashPaymentAsync(Guid enrollmentId, RecordPaymentRequest request, CancellationToken cancellationToken = default); }`
- `src/Eleven.Application/Common/Interfaces/IPaymentRefundService.cs`: `public interface IPaymentRefundService { Task<Result<RefundPaymentResult>> RefundAsync(Guid paymentId, string reason, CancellationToken cancellationToken = default); }`
- `src/Eleven.Application/Common/Interfaces/IEnrollmentStatusService.cs`: `public interface IEnrollmentStatusService { Task<Result<EnrollmentDetailDto>> ChangeStatusAsync(Guid enrollmentId, EnrollmentAction action, string? reason = null, CancellationToken cancellationToken = default); }`
- `src/Eleven.Application/Common/Interfaces/IOverdueDetectionService.cs`: `public interface IOverdueDetectionService { Task<int> MarkOverdueAsync(DateOnly today, CancellationToken cancellationToken = default); }`
- `src/Eleven.Application/Common/Interfaces/IStudentEnrollmentQueryService.cs`: `public interface IStudentEnrollmentQueryService { Task<Result<IReadOnlyList<StudentEnrollmentDto>>> GetMyEnrollmentsAsync(CancellationToken cancellationToken = default); Task<Result<StudentEnrollmentInstallmentsDto>> GetMyEnrollmentInstallmentsAsync(Guid enrollmentId, CancellationToken cancellationToken = default); Task<Result<PagedResult<StudentPaymentDto>>> GetMyPaymentsAsync(int page, int pageSize, CancellationToken cancellationToken = default); }`
- `src/Eleven.Application/Enrollments/DTOs/EnrollmentDtos.cs`: `CreateEnrollmentRequest`, `EnrollmentDetailDto`, `InstallmentDetailDto`, `AdminEnrollmentSummaryDto`, `EnrollmentInstallmentsDto`, `InstallmentItemDto`.
- `src/Eleven.Application/Enrollments/Status/EnrollmentStatusDtos.cs`: `ChangeEnrollmentStatusRequest(EnrollmentAction Action, string? Reason = null)`
- `src/Eleven.Application/Enrollments/Status/ChangeEnrollmentStatusCommand.cs`: `ChangeEnrollmentStatusCommand(Guid EnrollmentId, EnrollmentAction Action, string? Reason = null) : ICommand<EnrollmentDetailDto>`
- `src/Eleven.Application/Enrollments/Mappers/EnrollmentMapper.cs`: `public static class EnrollmentMapper { public static EnrollmentDetailDto ToDetailDto(Enrollment enrollment, DateOnly today); }`
- `src/Eleven.Application/Me/Enrollments/DTOs/StudentEnrollmentDtos.cs`: `StudentEnrollmentDto`, `StudentInstallmentDto`, `StudentEnrollmentInstallmentsDto`, `StudentPaymentAllocationDto`, `StudentPaymentDto`.
- `src/Eleven.Application/Me/Enrollments/Queries/`: `GetMyEnrollmentsQuery`, `GetMyEnrollmentInstallmentsQuery`, `GetMyPaymentsQuery`.
- `src/Eleven.Application/Payments/Record/RecordPaymentDtos.cs`: `RecordPaymentRequest`, `PaymentAllocationDto`, `PaymentDto`, `RecordCashPaymentResult`.
- `src/Eleven.Application/Payments/Refund/RefundPaymentDtos.cs`: `RefundPaymentRequest`, `RefundPaymentAllocationDto`, `RefundedPaymentDto`, `RefundPaymentResult`.
- `src/Eleven.Infrastructure/Catalog/Pricing/PricingInputBuilder.cs`: `public class PricingInputBuilder(ElevenDbContext dbContext) : IPricingInputBuilder`
- `src/Eleven.Infrastructure/Catalog/Enrollments/EnrollmentService.cs`: `public class EnrollmentService(...) : IEnrollmentService`
- `src/Eleven.Infrastructure/Catalog/Enrollments/EnrollmentQueryService.cs`: `public class EnrollmentQueryService(...) : IEnrollmentQueryService`
- `src/Eleven.Infrastructure/Catalog/Enrollments/EnrollmentStatusService.cs`: `public class EnrollmentStatusService(...) : IEnrollmentStatusService`
- `src/Eleven.Infrastructure/Catalog/Enrollments/OverdueDetectionService.cs`: `public class OverdueDetectionService(...) : IOverdueDetectionService`
- `src/Eleven.Infrastructure/Catalog/Enrollments/OverdueDetectionHostedService.cs`: `public class OverdueDetectionHostedService(IServiceProvider serviceProvider, IConfiguration configuration, ILogger<OverdueDetectionHostedService> logger) : BackgroundService`
- `src/Eleven.Infrastructure/Catalog/Enrollments/StudentEnrollmentQueryService.cs`: `public class StudentEnrollmentQueryService(...) : IStudentEnrollmentQueryService`
- `src/Eleven.Infrastructure/Catalog/Payments/PaymentService.cs`: `public class PaymentService(...) : IPaymentService`
- `src/Eleven.Infrastructure/Catalog/Payments/PaymentRefundService.cs`: `public class PaymentRefundService(...) : IPaymentRefundService`
- `src/Eleven.Api/Controllers/AdminEnrollmentsController.cs`: `[Authorize] [Route("api/v{version:apiVersion}/admin/enrollments")] public class AdminEnrollmentsController(IDispatcher dispatcher) : BaseApiController`
- `src/Eleven.Api/Controllers/AdminEnrollmentStatusController.cs`: `[Authorize] [Route("api/v{version:apiVersion}/admin/enrollments")] public class AdminEnrollmentStatusController(IDispatcher dispatcher) : BaseApiController`
- `src/Eleven.Api/Controllers/AdminPaymentsController.cs`: `[Authorize] [Route("api/v{version:apiVersion}/admin")] public class AdminPaymentsController(IDispatcher dispatcher) : BaseApiController`
- `src/Eleven.Api/Controllers/AdminPaymentRefundsController.cs`: `[Authorize] [Route("api/v{version:apiVersion}/admin/payments")] public class AdminPaymentRefundsController(IDispatcher dispatcher) : BaseApiController`
- `src/Eleven.Api/Controllers/MeEnrollmentsController.cs`: `[Authorize] [Route("api/v{version:apiVersion}/me")] public class MeEnrollmentsController(IDispatcher dispatcher) : BaseApiController`

## Done log
- T1: Pure enums (EnrollmentStatus, InstallmentStatus, PaymentStatus, PaymentMethod), ScheduleItem, InstallmentScheduleGenerator (month-clamped anchor day), AcademyDate.Today (tz conversion), unit tests.
- T2: Pure payment allocator (InstallmentState, AllocationLine, PaymentAllocator.Allocate with target/FIFO, PaymentAllocator.Apply/Reverse state transitions, domain errors: Payment.AmountInvalid, Payment.ExceedsOutstanding, Payment.TargetNotFound, Payment.TargetNotPayable, Payment.ExceedsInstallment, Payment.NothingToPay), unit tests.
- T3: Pure effective status (InstallmentRules), balance calculations (BalanceCalculator & EnrollmentBalance), and access policy (EnrollmentAccessPolicy & AccessDecision with status gate and grace period enforcement), unit tests.
- T4: M5 schema and EF configurations landed in `M5_EnrollmentSchema` migration, AcademyOptions with ValidateOnStart, FakeDateTimeProvider and EnrollmentTestData, idempotent GraceDays seed, and 4 schema integration tests.
- T5: Enrollment creation service (IEnrollmentService, EnrollmentService with Serializable transaction, ICohortSeatService reservation, IPricingInputBuilder with DiscountRedemption counting, EnrollmentMapper, and 11 integration tests covering all required happy paths, limits, and concurrency).
- T6: Admin enrollment endpoints (POST /api/v1/admin/enrollments with 201 + Location, GET /api/v1/admin/enrollments paginated with filters, GET /api/v1/admin/enrollments/{id}, GET /api/v1/admin/enrollments/{id}/installments with effective Overdue status and balance calculation, commands, queries, validators, IEnrollmentQueryService, EnrollmentQueryService, AdminEnrollmentsController, and 8 integration tests).
- T7: Cash payment recording (IPaymentService, PaymentService with RepeatableRead transaction, AdminPaymentsController `POST /api/v1/admin/enrollments/{id}/payments` with 201/200, RecordCashPaymentCommand, idempotency via ClientRequestId, concurrency handling with 409, and 10 integration tests).
- T8: Refund a payment (IPaymentRefundService, PaymentRefundService with RepeatableRead transaction reversing allocations via PaymentAllocator.Reverse, AdminPaymentRefundsController `POST /api/v1/admin/payments/{id}/refund` with permission payments.refund, and 8 integration tests).
- T9: Enrollment status transitions (EnrollmentTransitions pure domain rules with full matrix coverage, IEnrollmentStatusService, EnrollmentStatusService with seat release via ICohortSeatService on Cancel, unpaid installments waiving, Notes tracking, AdminEnrollmentStatusController `PATCH /api/v1/admin/enrollments/{id}/status` with enrollments.write permission, 18 domain unit tests, and 9 integration tests).
- T10: Overdue detection (IOverdueDetectionService, OverdueDetectionService using single atomic ExecuteUpdateAsync filtering by DueDate < today, PaidAmount < Amount, and Active/Suspended enrollment status, OverdueDetectionHostedService background worker using PeriodicTimer with configurable Overdue:Enabled and Overdue:IntervalHours, registered in DependencyInjection, and 6 integration tests).
- T11: Student enrollment endpoints (IStudentEnrollmentQueryService, StudentEnrollmentQueryService scoped to authenticated user via ICurrentUserService.UserId, MeEnrollmentsController with `GET /api/v1/me/enrollments`, `GET /api/v1/me/enrollments/{id}/installments` with effective Overdue status and balance, and `GET /api/v1/me/payments` paginated newest first, student-facing DTOs scrubbed of admin/gateway internals, and 11 integration tests).


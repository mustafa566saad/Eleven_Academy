using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;

namespace Eleven.Application.Pricing.Discounts.DTOs;

public record AdminDiscountDto(
    Guid Id,
    string? Code,
    string Name,
    DiscountType Type,
    decimal Value,
    DiscountScope Scope,
    Guid? ScopeEntityId,
    int? GlobalLimit,
    int UsageCount,
    int? PerUserLimit,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt,
    bool IsActive,
    StackingPolicy Stacking,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    int? PerStudentLimit = null, decimal? MaxDiscountAmount = null,
    Guid[]? EligibleStudentIds = null, Guid[]? CourseIds = null, Guid[]? CohortIds = null,
    Guid[]? PackageIds = null, Guid[]? PlanIds = null, string? Version = null, bool IsAvailable = false, int Reserved = 0);

public record CreateDiscountRequest(
    string? Code,
    string Name,
    DiscountType Type,
    decimal Value,
    DiscountScope Scope = DiscountScope.All,
    Guid? ScopeEntityId = null,
    int? GlobalLimit = null,
    int? PerUserLimit = null,
    DateTimeOffset? StartsAt = null,
    DateTimeOffset? EndsAt = null,
    bool IsActive = true,
    StackingPolicy Stacking = StackingPolicy.Stackable,
    int? PerStudentLimit = null, decimal? MaxDiscountAmount = null,
    Guid[]? EligibleStudentIds = null, Guid[]? CourseIds = null, Guid[]? CohortIds = null,
    Guid[]? PackageIds = null, Guid[]? PlanIds = null, string? Version = null);

public record UpdateDiscountRequest(
    string? Code,
    string Name,
    DiscountType Type,
    decimal Value,
    DiscountScope Scope = DiscountScope.All,
    Guid? ScopeEntityId = null,
    int? GlobalLimit = null,
    int? PerUserLimit = null,
    DateTimeOffset? StartsAt = null,
    DateTimeOffset? EndsAt = null,
    bool IsActive = true,
    StackingPolicy Stacking = StackingPolicy.Stackable,
    int? PerStudentLimit = null, decimal? MaxDiscountAmount = null,
    Guid[]? EligibleStudentIds = null, Guid[]? CourseIds = null, Guid[]? CohortIds = null,
    Guid[]? PackageIds = null, Guid[]? PlanIds = null, string? Version = null);

public record DiscountPatch(string Version, string? Code = null, string? Name = null, DiscountType? Type = null,
    decimal? Value = null, DiscountScope? Scope = null, int? GlobalLimit = null, int? PerStudentLimit = null,
    decimal? MaxDiscountAmount = null, DateTimeOffset? StartsAt = null, DateTimeOffset? EndsAt = null,
    bool? IsActive = null, StackingPolicy? Stacking = null, Guid[]? EligibleStudentIds = null,
    Guid[]? CourseIds = null, Guid[]? CohortIds = null, Guid[]? PackageIds = null, Guid[]? PlanIds = null,
    bool ClearAudience = false, bool ClearLimits = false, bool ClearDates = false, bool ClearCap = false);
public record DiscountStatus([property: System.Text.Json.Serialization.JsonRequired] bool IsActive, string Version);
public record PromotionStatistics(int Redeemed, int Reserved, int? Remaining, int UniqueStudents,
    int PeriodRedemptions, decimal DiscountGranted, decimal NetSales, decimal Refunds, string Currency);
public record RedemptionDto(Guid Id, Guid StudentId, Guid? RequestId, Guid? EnrollmentId, RedemptionStatus Status,
    string? Code, decimal? Savings, DateTimeOffset AppliedAt, DateTimeOffset? RedeemedAt,
    DateTimeOffset? ReservedUntil, DateTimeOffset? ReleasedAt);

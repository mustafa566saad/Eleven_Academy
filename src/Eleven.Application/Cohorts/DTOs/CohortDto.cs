using Eleven.Domain.Enums;

namespace Eleven.Application.Cohorts.DTOs;

/// <summary>
/// Data transfer object representing a cohort.
/// EnrolledCount is read-only; AvailableSeats is computed based on Capacity and EnrolledCount.
/// </summary>
public record CohortDto(
    Guid Id,
    Guid CourseId,
    string Code,
    DateOnly StartDate,
    DateOnly EndDate,
    int? Capacity,
    int EnrolledCount,
    int? AvailableSeats,
    CohortStatus Status,
    string? Location,
    string? Notes,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt, bool IsTrial = false, int ReservedSeats = 0);

/// <summary>
/// Request payload to create a new cohort.
/// </summary>
public record CreateCohortRequest(
    Guid CourseId,
    string Code,
    DateOnly StartDate,
    DateOnly EndDate,
    int? Capacity,
    CohortStatus Status = CohortStatus.Draft,
    string? Location = null,
    string? Notes = null);

/// <summary>
/// Request payload to update an existing cohort.
/// EnrolledCount is not writable via the API.
/// </summary>
public record UpdateCohortRequest(
    Guid CourseId,
    string Code,
    DateOnly StartDate,
    DateOnly EndDate,
    int? Capacity,
    CohortStatus Status,
    string? Location = null,
    string? Notes = null);

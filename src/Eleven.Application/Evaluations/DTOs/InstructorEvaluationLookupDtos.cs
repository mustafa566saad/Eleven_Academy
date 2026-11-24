using Eleven.Domain.Enrollments;

namespace Eleven.Application.Evaluations.DTOs;

public sealed record CohortCriterionLookupDto(
    Guid Id,
    string Name,
    string? Description,
    decimal MaxScore,
    int DisplayOrder);

public sealed record CohortRubricLookupDto(
    Guid Id,
    string Name,
    string? Description,
    IReadOnlyList<CohortCriterionLookupDto> Criteria);

public sealed record CohortEvaluableStudentDto(
    Guid StudentId,
    string FullName,
    EnrollmentStatus EnrollmentStatus);

namespace Eleven.Application.Reports.DTOs;

public sealed record EnrollmentsReportQuery(
    DateOnly? From = null,
    DateOnly? To = null,
    Guid? CourseId = null,
    Guid? CohortId = null);

public sealed record EnrollmentStatusCountsDto(
    int Active,
    int Suspended,
    int Completed,
    int Cancelled,
    int Total);

public sealed record CohortEnrollmentReportItemDto(
    Guid CourseId,
    string CourseTitle,
    Guid CohortId,
    string CohortCode,
    int Active,
    int Suspended,
    int Completed,
    int Cancelled,
    int TotalCount);

public sealed record EnrollmentsReportResponse(
    int TotalEnrollments,
    EnrollmentStatusCountsDto StatusBreakdown,
    IReadOnlyList<CohortEnrollmentReportItemDto> Items);

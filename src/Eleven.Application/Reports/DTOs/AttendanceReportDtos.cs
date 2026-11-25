namespace Eleven.Application.Reports.DTOs;

public sealed record AttendanceReportQuery(
    Guid? CohortId = null,
    DateOnly? From = null,
    DateOnly? To = null);

public sealed record AttendanceMetricsDto(
    int Present,
    int Late,
    int Absent,
    int Excused,
    decimal? AttendancePercentage);

public sealed record CohortAttendanceReportItemDto(
    Guid CohortId,
    string CohortCode,
    string CourseTitle,
    int Present,
    int Late,
    int Absent,
    int Excused,
    decimal? AttendancePercentage);

public sealed record AttendanceReportResponse(
    AttendanceMetricsDto Overall,
    IReadOnlyList<CohortAttendanceReportItemDto> Cohorts);

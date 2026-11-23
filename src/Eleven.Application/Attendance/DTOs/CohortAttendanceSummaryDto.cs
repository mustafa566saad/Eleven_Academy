using Eleven.Domain.Attendance;
using Eleven.Domain.Common;

namespace Eleven.Application.Attendance.DTOs;

public sealed record StudentAttendanceSummaryDto(
    Guid StudentId,
    string Name,
    int Present,
    int Absent,
    int Late,
    int Excused,
    int Total,
    decimal? Percentage);

public sealed record CohortAttendanceSummaryDto(
    Guid CohortId,
    AttendanceSummary Cohort,
    PagedResult<StudentAttendanceSummaryDto> Students);

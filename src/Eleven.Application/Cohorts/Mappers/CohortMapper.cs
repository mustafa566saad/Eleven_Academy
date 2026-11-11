using Eleven.Application.Cohorts.DTOs;
using Eleven.Domain.Entities;

namespace Eleven.Application.Cohorts.Mappers;

public static class CohortMapper
{
    public static CohortDto ToDto(Cohort c)
    {
        int? availableSeats = c.Capacity.HasValue
            ? Math.Max(0, c.Capacity.Value - c.EnrolledCount)
            : null;

        return new CohortDto(
            c.Id,
            c.CourseId,
            c.Code,
            c.StartDate,
            c.EndDate,
            c.Capacity,
            c.EnrolledCount,
            availableSeats,
            c.Status,
            c.Location,
            c.Notes,
            c.CreatedAt,
            c.UpdatedAt);
    }
}

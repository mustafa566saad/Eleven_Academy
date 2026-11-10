using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Courses.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Courses.Queries;

/// <summary>
/// Query to retrieve the ordered list of instructors assigned to a course.
/// </summary>
public record GetCourseInstructorsQuery(Guid CourseId) : IQuery<IReadOnlyList<CourseInstructorDto>>;

public class GetCourseInstructorsQueryHandler : IQueryHandler<GetCourseInstructorsQuery, IReadOnlyList<CourseInstructorDto>>
{
    private readonly ICourseInstructorService _courseInstructorService;

    public GetCourseInstructorsQueryHandler(ICourseInstructorService courseInstructorService)
    {
        _courseInstructorService = courseInstructorService;
    }

    public Task<Result<IReadOnlyList<CourseInstructorDto>>> HandleAsync(
        GetCourseInstructorsQuery query,
        CancellationToken cancellationToken = default)
    {
        return _courseInstructorService.GetInstructorsAsync(query.CourseId, cancellationToken);
    }
}


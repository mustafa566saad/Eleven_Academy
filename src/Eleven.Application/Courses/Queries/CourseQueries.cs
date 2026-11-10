using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Courses.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Courses.Queries;

/// <summary>
/// Query to retrieve a paginated list of courses for administration, with optional IsPublished filtering.
/// </summary>
public record GetAdminCoursesQuery(
    bool? IsPublished = null,
    int Page = 1,
    int PageSize = 10) : IQuery<PagedResult<AdminCourseDto>>;

public class GetAdminCoursesQueryHandler : IQueryHandler<GetAdminCoursesQuery, PagedResult<AdminCourseDto>>
{
    private readonly ICourseService _courseService;

    public GetAdminCoursesQueryHandler(ICourseService courseService)
    {
        _courseService = courseService;
    }

    public Task<Result<PagedResult<AdminCourseDto>>> HandleAsync(GetAdminCoursesQuery query, CancellationToken cancellationToken = default)
    {
        return _courseService.GetAdminCoursesAsync(
            query.IsPublished,
            query.Page,
            query.PageSize,
            cancellationToken);
    }
}

/// <summary>
/// Query to retrieve an administrative course profile by ID.
/// </summary>
public record GetAdminCourseByIdQuery(Guid Id) : IQuery<AdminCourseDto>;

public class GetAdminCourseByIdQueryHandler : IQueryHandler<GetAdminCourseByIdQuery, AdminCourseDto>
{
    private readonly ICourseService _courseService;

    public GetAdminCourseByIdQueryHandler(ICourseService courseService)
    {
        _courseService = courseService;
    }

    public Task<Result<AdminCourseDto>> HandleAsync(GetAdminCourseByIdQuery query, CancellationToken cancellationToken = default)
    {
        return _courseService.GetByIdAsync(query.Id, cancellationToken);
    }
}


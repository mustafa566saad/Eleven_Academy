using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Courses.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Courses.Queries;

/// <summary>
/// Query to retrieve a published course's public details along with active instructors.
/// </summary>
public record GetPublicCourseByIdQuery(Guid Id) : IQuery<CourseDetailDto>;

public class GetPublicCourseByIdQueryHandler : IQueryHandler<GetPublicCourseByIdQuery, CourseDetailDto>
{
    private readonly ICatalogQueryService _catalogQueryService;
    private readonly ILanguageContext _languageContext;

    public GetPublicCourseByIdQueryHandler(
        ICatalogQueryService catalogQueryService,
        ILanguageContext languageContext)
    {
        _catalogQueryService = catalogQueryService;
        _languageContext = languageContext;
    }

    public Task<Result<CourseDetailDto>> HandleAsync(
        GetPublicCourseByIdQuery query,
        CancellationToken cancellationToken = default)
    {
        return _catalogQueryService.GetPublicCourseByIdAsync(
            query.Id,
            _languageContext.Language,
            cancellationToken);
    }
}

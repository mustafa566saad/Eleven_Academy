using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Courses.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Courses.Queries;

/// <summary>
/// Query to retrieve a paginated list of published courses for public display.
/// </summary>
public record GetPublicCoursesQuery(
    string? Q = null,
    Guid? InstructorId = null,
    string? Slug = null,
    int Page = 1,
    int PageSize = 10) : IQuery<PagedResult<CourseDto>>;

public class GetPublicCoursesQueryValidator : AbstractValidator<GetPublicCoursesQuery>
{
    public GetPublicCoursesQueryValidator()
    {
        RuleFor(x => x.Page)
            .GreaterThanOrEqualTo(1).WithMessage("Page must be greater than or equal to 1.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100).WithMessage("Page size must be between 1 and 100.");
    }
}

public class GetPublicCoursesQueryHandler : IQueryHandler<GetPublicCoursesQuery, PagedResult<CourseDto>>
{
    private readonly ICatalogQueryService _catalogQueryService;
    private readonly ILanguageContext _languageContext;

    public GetPublicCoursesQueryHandler(
        ICatalogQueryService catalogQueryService,
        ILanguageContext languageContext)
    {
        _catalogQueryService = catalogQueryService;
        _languageContext = languageContext;
    }

    public Task<Result<PagedResult<CourseDto>>> HandleAsync(
        GetPublicCoursesQuery query,
        CancellationToken cancellationToken = default)
    {
        return _catalogQueryService.GetPublicCoursesAsync(
            _languageContext.Language,
            query.Q,
            query.InstructorId,
            query.Slug,
            query.Page,
            query.PageSize,
            cancellationToken);
    }
}

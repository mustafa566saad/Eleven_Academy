using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Instructors.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Instructors.Queries;

/// <summary>
/// Query to retrieve a paginated list of instructors for administration, with optional IsActive filtering.
/// </summary>
public record GetAdminInstructorsQuery(
    bool? IsActive = null,
    int Page = 1,
    int PageSize = 10) : IQuery<PagedResult<AdminInstructorDto>>;

public class GetAdminInstructorsQueryHandler : IQueryHandler<GetAdminInstructorsQuery, PagedResult<AdminInstructorDto>>
{
    private readonly IInstructorService _instructorService;

    public GetAdminInstructorsQueryHandler(IInstructorService instructorService)
    {
        _instructorService = instructorService;
    }

    public Task<Result<PagedResult<AdminInstructorDto>>> HandleAsync(GetAdminInstructorsQuery query, CancellationToken cancellationToken = default)
    {
        return _instructorService.GetAdminInstructorsAsync(
            query.IsActive,
            query.Page,
            query.PageSize,
            cancellationToken);
    }
}

/// <summary>
/// Query to retrieve an administrative instructor profile by ID.
/// </summary>
public record GetAdminInstructorByIdQuery(Guid Id) : IQuery<AdminInstructorDto>;

public class GetAdminInstructorByIdQueryHandler : IQueryHandler<GetAdminInstructorByIdQuery, AdminInstructorDto>
{
    private readonly IInstructorService _instructorService;

    public GetAdminInstructorByIdQueryHandler(IInstructorService instructorService)
    {
        _instructorService = instructorService;
    }

    public Task<Result<AdminInstructorDto>> HandleAsync(GetAdminInstructorByIdQuery query, CancellationToken cancellationToken = default)
    {
        return _instructorService.GetByIdAsync(query.Id, cancellationToken);
    }
}

/// <summary>
/// Query to retrieve a public list of active instructors ordered by DisplayOrder, localized for the current request language.
/// </summary>
public record GetPublicInstructorsQuery(
    int Page = 1,
    int PageSize = 10) : IQuery<PagedResult<InstructorDto>>;

public class GetPublicInstructorsQueryHandler : IQueryHandler<GetPublicInstructorsQuery, PagedResult<InstructorDto>>
{
    private readonly IInstructorService _instructorService;
    private readonly ILanguageContext _languageContext;

    public GetPublicInstructorsQueryHandler(
        IInstructorService instructorService,
        ILanguageContext languageContext)
    {
        _instructorService = instructorService;
        _languageContext = languageContext;
    }

    public Task<Result<PagedResult<InstructorDto>>> HandleAsync(GetPublicInstructorsQuery query, CancellationToken cancellationToken = default)
    {
        return _instructorService.GetPublicInstructorsAsync(
            _languageContext.Language,
            query.Page,
            query.PageSize,
            cancellationToken);
    }
}

using Eleven.Application.Cohorts.DTOs;
using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Enums;
using FluentValidation;

namespace Eleven.Application.Cohorts.Queries;

public record GetAdminCohortsQuery(
    Guid? CourseId = null,
    CohortStatus? Status = null,
    int Page = 1,
    int PageSize = 10) : IQuery<PagedResult<CohortDto>>;

public class GetAdminCohortsQueryValidator : AbstractValidator<GetAdminCohortsQuery>
{
    public GetAdminCohortsQueryValidator()
    {
        RuleFor(x => x.Page)
            .GreaterThanOrEqualTo(1).WithMessage("Page number must be at least 1.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100).WithMessage("Page size must be between 1 and 100.");
    }
}

public class GetAdminCohortsQueryHandler : IQueryHandler<GetAdminCohortsQuery, PagedResult<CohortDto>>
{
    private readonly ICohortService _cohortService;

    public GetAdminCohortsQueryHandler(ICohortService cohortService)
    {
        _cohortService = cohortService;
    }

    public async Task<Result<PagedResult<CohortDto>>> HandleAsync(GetAdminCohortsQuery query, CancellationToken cancellationToken = default)
    {
        return await _cohortService.GetAdminCohortsAsync(
            query.CourseId,
            query.Status,
            query.Page,
            query.PageSize,
            cancellationToken);
    }
}

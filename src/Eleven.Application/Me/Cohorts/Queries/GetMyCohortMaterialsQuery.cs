using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Me.Cohorts.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Me.Cohorts.Queries;

public sealed record GetMyCohortMaterialsQuery(
    Guid CohortId,
    int Page = 1,
    int PageSize = 20) : IQuery<PagedResult<StudentMaterialDto>>;

public class GetMyCohortMaterialsQueryValidator : AbstractValidator<GetMyCohortMaterialsQuery>
{
    public GetMyCohortMaterialsQueryValidator()
    {
        RuleFor(x => x.CohortId)
            .NotEmpty().WithMessage("Cohort ID is required.");

        RuleFor(x => x.Page)
            .GreaterThanOrEqualTo(1).WithMessage("Page must be at least 1.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100).WithMessage("PageSize must be between 1 and 100.");
    }
}

public class GetMyCohortMaterialsQueryHandler(IStudentMaterialQueryService queryService)
    : IQueryHandler<GetMyCohortMaterialsQuery, PagedResult<StudentMaterialDto>>
{
    public Task<Result<PagedResult<StudentMaterialDto>>> HandleAsync(
        GetMyCohortMaterialsQuery query,
        CancellationToken cancellationToken = default)
    {
        return queryService.GetCohortMaterialsAsync(
            query.CohortId,
            query.Page,
            query.PageSize,
            cancellationToken);
    }
}

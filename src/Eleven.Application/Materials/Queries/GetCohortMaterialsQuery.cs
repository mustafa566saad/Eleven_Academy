using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Materials.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Materials.Queries;

public sealed record GetCohortMaterialsQuery(
    Guid CohortId,
    int Page = 1,
    int PageSize = 20) : IQuery<PagedResult<MaterialDto>>;

public class GetCohortMaterialsQueryValidator : AbstractValidator<GetCohortMaterialsQuery>
{
    public GetCohortMaterialsQueryValidator()
    {
        RuleFor(x => x.CohortId)
            .NotEmpty().WithMessage("Cohort ID is required.");

        RuleFor(x => x.Page)
            .GreaterThanOrEqualTo(1).WithMessage("Page must be at least 1.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100).WithMessage("PageSize must be between 1 and 100.");
    }
}

public class GetCohortMaterialsQueryHandler(IMaterialService materialService)
    : IQueryHandler<GetCohortMaterialsQuery, PagedResult<MaterialDto>>
{
    public Task<Result<PagedResult<MaterialDto>>> HandleAsync(
        GetCohortMaterialsQuery query,
        CancellationToken cancellationToken = default)
    {
        return materialService.GetByCohortAsync(
            query.CohortId,
            query.Page,
            query.PageSize,
            cancellationToken);
    }
}

using Eleven.Application.Cohorts.DTOs;
using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Cohorts.Queries;

public record GetAdminCohortByIdQuery(Guid Id) : IQuery<CohortDto>;

public class GetAdminCohortByIdQueryValidator : AbstractValidator<GetAdminCohortByIdQuery>
{
    public GetAdminCohortByIdQueryValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Cohort ID is required.");
    }
}

public class GetAdminCohortByIdQueryHandler : IQueryHandler<GetAdminCohortByIdQuery, CohortDto>
{
    private readonly ICohortService _cohortService;

    public GetAdminCohortByIdQueryHandler(ICohortService cohortService)
    {
        _cohortService = cohortService;
    }

    public async Task<Result<CohortDto>> HandleAsync(GetAdminCohortByIdQuery query, CancellationToken cancellationToken = default)
    {
        return await _cohortService.GetByIdAsync(query.Id, cancellationToken);
    }
}

using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Me.Cohorts.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Me.Cohorts.Queries;

public record GetMyCohortSessionsQuery(Guid CohortId) : IQuery<IReadOnlyList<StudentCohortSessionDto>>;

public class GetMyCohortSessionsQueryValidator : AbstractValidator<GetMyCohortSessionsQuery>
{
    public GetMyCohortSessionsQueryValidator()
    {
        RuleFor(x => x.CohortId)
            .NotEmpty().WithMessage("Cohort ID is required.");
    }
}

public class GetMyCohortSessionsQueryHandler(IStudentCohortSessionQueryService queryService)
    : IQueryHandler<GetMyCohortSessionsQuery, IReadOnlyList<StudentCohortSessionDto>>
{
    public Task<Result<IReadOnlyList<StudentCohortSessionDto>>> HandleAsync(
        GetMyCohortSessionsQuery query,
        CancellationToken cancellationToken = default)
    {
        return queryService.GetCohortSessionsAsync(query.CohortId, cancellationToken);
    }
}

using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Sessions.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Sessions.Queries;

public record GetCohortSessionsQuery(Guid CohortId) : IQuery<IReadOnlyList<AdminSessionDto>>;

public class GetCohortSessionsQueryValidator : AbstractValidator<GetCohortSessionsQuery>
{
    public GetCohortSessionsQueryValidator()
    {
        RuleFor(x => x.CohortId)
            .NotEmpty().WithMessage("Cohort ID is required.");
    }
}

public class GetCohortSessionsQueryHandler : IQueryHandler<GetCohortSessionsQuery, IReadOnlyList<AdminSessionDto>>
{
    private readonly ISessionService _sessionService;

    public GetCohortSessionsQueryHandler(ISessionService sessionService)
    {
        _sessionService = sessionService;
    }

    public async Task<Result<IReadOnlyList<AdminSessionDto>>> HandleAsync(
        GetCohortSessionsQuery query,
        CancellationToken cancellationToken = default)
    {
        return await _sessionService.GetCohortSessionsAsync(query.CohortId, cancellationToken);
    }
}

using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Me.Assignments.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Me.Assignments.Queries;

public sealed record GetMyCohortAssignmentsQuery(
    Guid CohortId,
    int Page = 1,
    int PageSize = 20) : IQuery<PagedResult<StudentAssignmentDto>>;

public class GetMyCohortAssignmentsQueryValidator : AbstractValidator<GetMyCohortAssignmentsQuery>
{
    public GetMyCohortAssignmentsQueryValidator()
    {
        RuleFor(x => x.CohortId)
            .NotEmpty().WithMessage("Cohort ID is required.");

        RuleFor(x => x.Page)
            .GreaterThanOrEqualTo(1).WithMessage("Page must be at least 1.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100).WithMessage("PageSize must be between 1 and 100.");
    }
}

public class GetMyCohortAssignmentsQueryHandler(IStudentAssignmentQueryService queryService)
    : IQueryHandler<GetMyCohortAssignmentsQuery, PagedResult<StudentAssignmentDto>>
{
    public Task<Result<PagedResult<StudentAssignmentDto>>> HandleAsync(
        GetMyCohortAssignmentsQuery query,
        CancellationToken cancellationToken = default)
    {
        return queryService.GetCohortAssignmentsAsync(
            query.CohortId,
            query.Page,
            query.PageSize,
            cancellationToken);
    }
}

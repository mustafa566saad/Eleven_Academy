using Eleven.Application.Assignments.DTOs;
using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Assignments.Queries;

public sealed record GetCohortAssignmentsQuery(
    Guid CohortId,
    string? Filter = null,
    int Page = 1,
    int PageSize = 20) : IQuery<PagedResult<AssignmentSummaryDto>>;

public class GetCohortAssignmentsQueryValidator : AbstractValidator<GetCohortAssignmentsQuery>
{
    public GetCohortAssignmentsQueryValidator()
    {
        RuleFor(x => x.CohortId)
            .NotEmpty().WithMessage("Cohort ID is required.");

        RuleFor(x => x.Filter)
            .Must(f => string.IsNullOrWhiteSpace(f) ||
                       f.Equals("upcoming", StringComparison.OrdinalIgnoreCase) ||
                       f.Equals("past", StringComparison.OrdinalIgnoreCase))
            .WithMessage("Filter must be 'upcoming' or 'past'.");

        RuleFor(x => x.Page)
            .GreaterThanOrEqualTo(1).WithMessage("Page must be at least 1.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100).WithMessage("PageSize must be between 1 and 100.");
    }
}

public class GetCohortAssignmentsQueryHandler(IAssignmentService assignmentService)
    : IQueryHandler<GetCohortAssignmentsQuery, PagedResult<AssignmentSummaryDto>>
{
    public Task<Result<PagedResult<AssignmentSummaryDto>>> HandleAsync(
        GetCohortAssignmentsQuery query,
        CancellationToken cancellationToken = default)
    {
        return assignmentService.GetByCohortAsync(
            query.CohortId,
            query.Filter,
            query.Page,
            query.PageSize,
            cancellationToken);
    }
}

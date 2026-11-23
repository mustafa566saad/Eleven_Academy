using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Submissions.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Submissions.Queries;

public sealed record GetAssignmentSubmissionsQuery(
    Guid AssignmentId,
    bool? Graded = null,
    bool? Late = null,
    string? Attempts = null,
    int Page = 1,
    int PageSize = 20) : IQuery<PagedResult<InstructorSubmissionSummaryDto>>;

public class GetAssignmentSubmissionsQueryValidator : AbstractValidator<GetAssignmentSubmissionsQuery>
{
    public GetAssignmentSubmissionsQueryValidator()
    {
        RuleFor(x => x.AssignmentId)
            .NotEmpty().WithMessage("Assignment ID is required.");

        RuleFor(x => x.Attempts)
            .Must(a => string.IsNullOrWhiteSpace(a) ||
                       a.Equals("latest", StringComparison.OrdinalIgnoreCase) ||
                       a.Equals("all", StringComparison.OrdinalIgnoreCase))
            .WithMessage("Attempts filter must be 'latest' or 'all'.");

        RuleFor(x => x.Page)
            .GreaterThanOrEqualTo(1).WithMessage("Page must be at least 1.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100).WithMessage("PageSize must be between 1 and 100.");
    }
}

public class GetAssignmentSubmissionsQueryHandler(IGradingService gradingService)
    : IQueryHandler<GetAssignmentSubmissionsQuery, PagedResult<InstructorSubmissionSummaryDto>>
{
    public Task<Result<PagedResult<InstructorSubmissionSummaryDto>>> HandleAsync(
        GetAssignmentSubmissionsQuery query,
        CancellationToken cancellationToken = default)
    {
        return gradingService.GetByAssignmentAsync(
            query.AssignmentId,
            query.Graded,
            query.Late,
            query.Attempts,
            query.Page,
            query.PageSize,
            cancellationToken);
    }
}

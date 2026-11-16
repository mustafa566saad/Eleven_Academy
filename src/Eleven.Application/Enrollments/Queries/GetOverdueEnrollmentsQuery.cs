using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Enrollments.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Enrollments.Queries;

public record GetOverdueEnrollmentsQuery(
    Guid? CohortId = null,
    Guid? StudentId = null,
    bool? ExceedsGrace = null,
    int? MinDaysOverdue = null,
    int Page = 1,
    int PageSize = 10) : IQuery<PagedResult<OverdueEnrollmentDto>>;

public class GetOverdueEnrollmentsQueryValidator : AbstractValidator<GetOverdueEnrollmentsQuery>
{
    public GetOverdueEnrollmentsQueryValidator()
    {
        RuleFor(x => x.Page)
            .GreaterThanOrEqualTo(1).WithMessage("Page must be at least 1.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100).WithMessage("PageSize must be between 1 and 100.");
    }
}

public class GetOverdueEnrollmentsQueryHandler(IOverdueEnrollmentQueryService queryService)
    : IQueryHandler<GetOverdueEnrollmentsQuery, PagedResult<OverdueEnrollmentDto>>
{
    public Task<Result<PagedResult<OverdueEnrollmentDto>>> HandleAsync(
        GetOverdueEnrollmentsQuery query,
        CancellationToken cancellationToken = default)
    {
        return queryService.GetOverdueEnrollmentsAsync(
            query.CohortId,
            query.StudentId,
            query.ExceedsGrace,
            query.MinDaysOverdue,
            query.Page,
            query.PageSize,
            cancellationToken);
    }
}

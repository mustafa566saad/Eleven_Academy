using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Enrollments.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Enrollments;
using FluentValidation;

namespace Eleven.Application.Enrollments.Queries;

public record GetAdminEnrollmentsQuery(
    Guid? StudentId = null,
    Guid? CohortId = null,
    EnrollmentStatus? Status = null,
    int Page = 1,
    int PageSize = 10) : IQuery<PagedResult<AdminEnrollmentSummaryDto>>;

public class GetAdminEnrollmentsQueryValidator : AbstractValidator<GetAdminEnrollmentsQuery>
{
    public GetAdminEnrollmentsQueryValidator()
    {
        RuleFor(x => x.Page)
            .GreaterThanOrEqualTo(1).WithMessage("Page must be at least 1.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100).WithMessage("PageSize must be between 1 and 100.");
    }
}

public class GetAdminEnrollmentsQueryHandler(IEnrollmentQueryService queryService)
    : IQueryHandler<GetAdminEnrollmentsQuery, PagedResult<AdminEnrollmentSummaryDto>>
{
    public Task<Result<PagedResult<AdminEnrollmentSummaryDto>>> HandleAsync(
        GetAdminEnrollmentsQuery query,
        CancellationToken cancellationToken = default)
    {
        return queryService.GetAdminEnrollmentsAsync(
            query.StudentId,
            query.CohortId,
            query.Status,
            query.Page,
            query.PageSize,
            cancellationToken);
    }
}

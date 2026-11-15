using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Me.Enrollments.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Me.Enrollments.Queries;

public record GetMyPaymentsQuery(
    int Page = 1,
    int PageSize = 10) : IQuery<PagedResult<StudentPaymentDto>>;

public class GetMyPaymentsQueryValidator : AbstractValidator<GetMyPaymentsQuery>
{
    public GetMyPaymentsQueryValidator()
    {
        RuleFor(x => x.Page)
            .GreaterThanOrEqualTo(1).WithMessage("Page must be at least 1.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100).WithMessage("PageSize must be between 1 and 100.");
    }
}

public class GetMyPaymentsQueryHandler(IStudentEnrollmentQueryService queryService)
    : IQueryHandler<GetMyPaymentsQuery, PagedResult<StudentPaymentDto>>
{
    public Task<Result<PagedResult<StudentPaymentDto>>> HandleAsync(
        GetMyPaymentsQuery query,
        CancellationToken cancellationToken = default)
    {
        return queryService.GetMyPaymentsAsync(query.Page, query.PageSize, cancellationToken);
    }
}

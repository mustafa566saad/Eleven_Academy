using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Enrollments.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Enrollments.Queries;

public record GetAdminEnrollmentByIdQuery(Guid Id) : IQuery<EnrollmentDetailDto>;

public class GetAdminEnrollmentByIdQueryHandler(IEnrollmentQueryService queryService)
    : IQueryHandler<GetAdminEnrollmentByIdQuery, EnrollmentDetailDto>
{
    public Task<Result<EnrollmentDetailDto>> HandleAsync(
        GetAdminEnrollmentByIdQuery query,
        CancellationToken cancellationToken = default)
    {
        return queryService.GetByIdAsync(query.Id, cancellationToken);
    }
}

using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Enrollments.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Enrollments.Queries;

public record GetEnrollmentInstallmentsQuery(Guid EnrollmentId) : IQuery<EnrollmentInstallmentsDto>;

public class GetEnrollmentInstallmentsQueryHandler(IEnrollmentQueryService queryService)
    : IQueryHandler<GetEnrollmentInstallmentsQuery, EnrollmentInstallmentsDto>
{
    public Task<Result<EnrollmentInstallmentsDto>> HandleAsync(
        GetEnrollmentInstallmentsQuery query,
        CancellationToken cancellationToken = default)
    {
        return queryService.GetInstallmentsAsync(query.EnrollmentId, cancellationToken);
    }
}

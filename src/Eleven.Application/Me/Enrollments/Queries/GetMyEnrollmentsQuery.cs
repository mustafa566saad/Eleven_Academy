using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Me.Enrollments.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Me.Enrollments.Queries;

public record GetMyEnrollmentsQuery : IQuery<IReadOnlyList<StudentEnrollmentDto>>;

public class GetMyEnrollmentsQueryHandler(IStudentEnrollmentQueryService queryService)
    : IQueryHandler<GetMyEnrollmentsQuery, IReadOnlyList<StudentEnrollmentDto>>
{
    public Task<Result<IReadOnlyList<StudentEnrollmentDto>>> HandleAsync(
        GetMyEnrollmentsQuery query,
        CancellationToken cancellationToken = default)
    {
        return queryService.GetMyEnrollmentsAsync(cancellationToken);
    }
}

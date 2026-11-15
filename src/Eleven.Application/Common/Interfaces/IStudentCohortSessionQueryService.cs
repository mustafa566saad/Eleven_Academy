using Eleven.Application.Me.Cohorts.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

public interface IStudentCohortSessionQueryService
{
    Task<Result<IReadOnlyList<StudentCohortSessionDto>>> GetCohortSessionsAsync(
        Guid cohortId,
        CancellationToken cancellationToken = default);
}

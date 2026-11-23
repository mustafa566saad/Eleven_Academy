using Eleven.Application.Me.Cohorts.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

public interface IStudentMaterialQueryService
{
    Task<Result<PagedResult<StudentMaterialDto>>> GetCohortMaterialsAsync(
        Guid cohortId,
        int page,
        int pageSize,
        CancellationToken ct = default);
}

using Eleven.Application.Pricing.Packages.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

public interface IPackageCourseService
{
    Task<Result<IReadOnlyList<PackageCourseDto>>> GetCoursesAsync(
        Guid packageId,
        CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<PackageCourseDto>>> AssignCoursesAsync(
        Guid packageId,
        IReadOnlyList<Guid> courseIds,
        CancellationToken cancellationToken = default);
}
